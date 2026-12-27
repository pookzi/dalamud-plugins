using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Network;
using GameObjectId = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId;
using StatusSheet = Lumina.Excel.Sheets.Status;

namespace PookziMeter;

/// <summary>
/// Counts the party's damage, healing, damage taken and deaths. The hooks only copy numbers into a queue; everything else happens in
/// Framework.Update. Reads what the game receives, sends nothing.
/// </summary>
internal sealed unsafe class MeterData : IDisposable
{
    private enum Kind : byte { Damage, Heal, Dot, Hot }
    private readonly record struct Hit(long Time, Kind Kind, uint Author, uint AuthorOwner, uint Target, uint Status, uint Amount,
        uint Ability = 0, bool Crit = false, bool Direct = false, uint Over = 0);
    private readonly record struct Credit(long Time, string Name, MeterKind Type, double Amount, uint Ability, bool Crit, bool Direct, double Over);
    private readonly record struct Member(string Name, uint Job, bool IsSelf);

    // ActionEffect types.
    private const byte EffectDamage = 3, EffectHeal = 4, EffectBlocked = 5, EffectParried = 6;
    // Effect.Param4 bits.
    private const byte FromTarget = 0x20, BigValue = 0x40, OnCaster = 0x80;
    // Effect.Param0 for damage, Param1 for healing.
    private const byte CritBit = 0x20, DirectBit = 0x40;
    // ActorControl categories: arg1 = status (0 = several added together), arg2 = amount, arg3 = source.
    private const uint HotTick = 0x604, DotTick = 0x605;

    private const long RefreshMs = 500;
    private const long GraceMs = 1500;   // short gaps in combat do not end the fight
    private const long PendingMs = 3000; // the opening hit can land before the combat flag
    private const long KillerMs = 10000; // an older hit is not what somebody died of
    private const long LookMs = 20000;   // time to read the numbers after a fight
    private const int MaxQueue = 20000;

    private readonly ConcurrentQueue<Hit> queue = new();
    private readonly List<Credit> pending = new();
    private readonly Dictionary<uint, Member> members = new();
    private readonly Dictionary<uint, uint> pets = new();
    private readonly Dictionary<uint, sbyte> statusKinds = new(); // 1 = DoT, 2 = HoT, 0 = neither
    private readonly List<(string Name, uint Status)> sharers = new();
    private readonly Dictionary<uint, (long Time, uint Ability, double Amount)> lastHurt = new();
    private readonly Dictionary<uint, bool> alive = new();

    private Hook<ActionEffectHandler.Delegates.Receive>? effectHook;
    private Hook<PacketDispatcher.Delegates.HandleActorControlPacket>? tickHook;
    private bool hookErrorLogged, updateErrorLogged;

    private readonly Dictionary<string, MeterTally> current = new(), overall = new();
    private bool fighting, partyInCombat;
    private long start, lastCombat, nextRefresh, overallDoneMs;

    /// <summary>False when the game function for damage/healing over time was not found.</summary>
    public bool HasTicks { get; private set; }

    public Dictionary<string, MeterTally> Tallies(bool all) => all ? overall : current;

    /// <summary>Fight length, or all fights added up.</summary>
    public double Seconds(bool all) => ((all ? overallDoneMs : 0) + (all && !fighting ? 0 : lastCombat - start)) / 1000.0;

    /// <summary>In a dungeon, trial, raid or anything else the game counts as a duty.</summary>
    public static bool InDuty => Svc.Condition[ConditionFlag.BoundByDuty] || Svc.Condition[ConditionFlag.BoundByDuty56] || Svc.Condition[ConditionFlag.BoundByDuty95];

    /// <summary>The party is fighting, or was a moment ago.</summary>
    public bool AroundFight => Environment.TickCount64 < lookUntil;
    private long lookUntil;

    public void Start()
    {
        var receive = (nint)ActionEffectHandler.MemberFunctionPointers.Receive;
        if (receive == 0) throw new InvalidOperationException("The meter does not know this game version yet.");
        effectHook = Svc.Hooks.HookFromAddress<ActionEffectHandler.Delegates.Receive>(receive, OnEffect);
        effectHook.Enable();

        HasTicks = false;
        var control = (nint)PacketDispatcher.MemberFunctionPointers.HandleActorControlPacket;
        if (control != 0)
        {
            try
            {
                tickHook = Svc.Hooks.HookFromAddress<PacketDispatcher.Delegates.HandleActorControlPacket>(control, OnControl);
                tickHook.Enable();
                HasTicks = true;
            }
            catch (Exception ex) { Svc.Log.Error(ex, "meter runs without DoTs and HoTs"); }
        }
        nextRefresh = 0;
        Svc.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Svc.Framework.Update -= OnUpdate;
        effectHook?.Dispose();
        tickHook?.Dispose();
        effectHook = null;
        tickHook = null;
        EndFight();
        queue.Clear();
        pending.Clear();
    }

    public void Reset()
    {
        current.Clear();
        overall.Clear();
        pending.Clear();
        lastHurt.Clear();
        fighting = false;
        overallDoneMs = 0;
        start = lastCombat = 0;
    }

    // ---- hooks: copy and leave ----

    private void OnEffect(uint casterId, Character* caster, Vector3* pos, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        try { CopyEffects(casterId, caster, header, effects, targets); }
        catch (Exception ex) { LogHookError(ex); }
        effectHook!.Original(casterId, caster, pos, header, effects, targets);
    }

    private void OnControl(uint entityId, uint category, uint arg1, uint arg2, uint arg3, uint arg4, uint arg5, uint arg6,
        uint arg7, uint arg8, GameObjectId targetId, bool isRecorded)
    {
        try
        {
            if (category is HotTick or DotTick && arg2 != 0 && queue.Count < MaxQueue)
                queue.Enqueue(new Hit(Environment.TickCount64, category == DotTick ? Kind.Dot : Kind.Hot, arg3, 0, entityId, arg1, arg2,
                    Over: category == HotTick ? Overheal(entityId, arg2) : 0));
        }
        catch (Exception ex) { LogHookError(ex); }
        tickHook!.Original(entityId, category, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, targetId, isRecorded);
    }

    private void CopyEffects(uint casterId, Character* caster, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        if (header == null || effects == null || targets == null || queue.Count >= MaxQueue) return;
        var now = Environment.TickCount64;
        var owner = caster != null ? caster->OwnerId : 0;
        // Items and such have their own id; what they do is in the spell id.
        uint ability = header->ActionType == 1 ? header->ActionId : header->SpellId;
        var count = Math.Min((int)header->NumTargets, 32);
        for (var t = 0; t < count; t++)
        {
            var target = targets[t].ObjectId;
            var list = effects[t].Effects;
            for (var i = 0; i < list.Length; i++)
            {
                ref readonly var e = ref list[i];
                var heal = e.Type == EffectHeal;
                if (!heal && e.Type is not (EffectDamage or EffectBlocked or EffectParried)) continue;
                // Crits are already in the value. Above 65535 the rest is in Param3.
                uint amount = e.Value;
                if ((e.Param4 & BigValue) != 0) amount += (uint)e.Param3 << 16;
                if (amount == 0) continue;

                var receiver = (e.Param4 & OnCaster) != 0 ? casterId : target;
                // Damage that lands on the attacker was reflected by the target.
                var byTarget = (e.Param4 & FromTarget) != 0 || (!heal && receiver == casterId && target != casterId);
                queue.Enqueue(new Hit(now, heal ? Kind.Heal : Kind.Damage, byTarget ? target : casterId, byTarget ? 0 : owner,
                    receiver, 0, amount, byTarget ? AbilityTally.Reflected : ability,
                    ((heal ? e.Param1 : e.Param0) & CritBit) != 0, !heal && (e.Param0 & DirectBit) != 0,
                    heal ? Overheal(receiver, amount) : 0));
            }
        }
    }

    private readonly record struct Healed(uint Hp, uint Added, long Time);
    private readonly Dictionary<uint, Healed> healed = new();
    private const long HealedMs = 1500;

    /// <summary>
    /// How much of a heal is too much. The game doesn't say, so go by the health missing right now. Health is updated a
    /// moment after the heal arrives, so heals that came in since its last change count as well.
    /// </summary>
    private uint Overheal(uint target, uint amount)
    {
        if (Svc.Objects.SearchByEntityId(target) is not ICharacter c || c.MaxHp == 0) return 0;
        var now = Environment.TickCount64;
        var hp = c.CurrentHp;
        var added = healed.TryGetValue(target, out var h) && h.Hp == hp && now - h.Time < HealedMs ? h.Added : 0;
        var missing = c.MaxHp > hp ? c.MaxHp - hp : 0;
        var room = missing > added ? missing - added : 0;
        var used = Math.Min(amount, room);
        if (healed.Count > 200) healed.Clear();
        healed[target] = new Healed(hp, added + used, now);
        return amount - used;
    }

    private void LogHookError(Exception ex)
    {
        if (hookErrorLogged) return;
        hookErrorLogged = true;
        Svc.Log.Error(ex, "meter could not read a hit");
    }

    // ---- counting, on the framework thread ----

    private void OnUpdate(IFramework framework)
    {
        try
        {
            var now = Environment.TickCount64;
            var checkDeaths = false;
            if (now >= nextRefresh)
            {
                nextRefresh = now + RefreshMs;
                RefreshParty();
                checkDeaths = true;
            }
            var inCombat = partyInCombat || Svc.Condition[ConditionFlag.InCombat];
            if (inCombat) lookUntil = now + LookMs;
            if (fighting)
            {
                if (inCombat) lastCombat = now;
                else if (now - lastCombat > GraceMs) EndFight();
            }
            while (queue.TryDequeue(out var hit)) Attribute(hit);
            if (checkDeaths) CheckDeaths(now);
            if (!fighting) TryStart(now, inCombat);
        }
        catch (Exception ex)
        {
            if (updateErrorLogged) return;
            updateErrorLogged = true;
            Svc.Log.Error(ex, "meter update failed");
        }
    }

    private void RefreshParty()
    {
        members.Clear();
        pets.Clear();
        partyInCombat = false;
        var me = Svc.Objects.LocalPlayer;
        if (me == null) return;

        for (var i = 0; i < Svc.Party.Length; i++)
        {
            var p = Svc.Party[i];
            if (p != null && IsRealId(p.EntityId)) members[p.EntityId] = new Member(p.Name.TextValue, p.ClassJob.RowId, false);
        }
        members[me.EntityId] = new Member(me.Name.TextValue, me.ClassJob.RowId, true);

        // Duty Support / Trust members are not in the party list.
        foreach (var o in Svc.Objects.CharacterManagerObjects)
            if (o is IBattleNpc { BattleNpcKind: BattleNpcSubKind.NpcPartyMember } npc && IsRealId(npc.EntityId))
                members[npc.EntityId] = new Member(npc.Name.TextValue, npc.ClassJob.RowId, false);

        foreach (var o in Svc.Objects.CharacterManagerObjects)
        {
            if (members.ContainsKey(o.EntityId))
            {
                if (o is ICharacter c && (c.StatusFlags & StatusFlags.InCombat) != 0) partyInCombat = true;
            }
            else if (members.ContainsKey(o.OwnerId)) pets[o.EntityId] = o.OwnerId;
        }
    }

    /// <summary>Counts everybody who was alive at the last look and is not any more.</summary>
    private void CheckDeaths(long now)
    {
        foreach (var (id, m) in members)
        {
            // Somebody too far away keeps what was seen last.
            if (Svc.Objects.SearchByEntityId(id) is not ICharacter c || c.MaxHp == 0) continue;
            var lives = c.CurrentHp > 0;
            var died = alive.TryGetValue(id, out var lived) && lived && !lives;
            alive[id] = lives;
            if (!died || !fighting) continue;
            var hit = lastHurt.TryGetValue(id, out var h) && now - h.Time < KillerMs;
            var death = new Death((now - start) / 1000.0, hit ? h.Ability : null, hit ? h.Amount : 0);
            foreach (var tally in new[] { Tally(current, m.Name), Tally(overall, m.Name) })
            {
                tally.Deaths++;
                tally.Falls.Add(death);
            }
        }
        if (alive.Count <= 200) return;
        alive.Clear();
        lastHurt.Clear();
    }

    private static bool IsRealId(uint id) => id is not (0 or 0xE0000000);

    private bool TryMember(uint id, uint owner, out Member m) =>
        members.TryGetValue(id, out m) || members.TryGetValue(owner, out m) ||
        (pets.TryGetValue(id, out var o) && members.TryGetValue(o, out m));

    private void Attribute(in Hit hit)
    {
        var heal = hit.Kind is Kind.Heal or Kind.Hot;
        var ability = hit.Kind is Kind.Dot or Kind.Hot ? AbilityTally.OverTime | hit.Status : hit.Ability;
        // Damage to ourselves is damage taken, not damage done. A pet's is neither.
        if (!heal && TryMember(hit.Target, 0, out _))
        {
            if (!members.TryGetValue(hit.Target, out var victim)) return;
            lastHurt[hit.Target] = (hit.Time, ability, hit.Amount);
            Add(new Credit(hit.Time, victim.Name, MeterKind.Taken, hit.Amount, ability, hit.Crit, false, 0));
            return;
        }

        if (hit.Kind is Kind.Dot or Kind.Hot && hit.Status == 0 && SplitTick(hit, heal)) return;
        if (TryMember(hit.Author, hit.AuthorOwner, out var m))
            Add(new Credit(hit.Time, m.Name, heal ? MeterKind.Healing : MeterKind.Damage, hit.Amount, ability, hit.Crit, hit.Direct, hit.Over));
    }

    /// <summary>The server adds all plain DoTs on a target into one number, so share it equally between their owners.</summary>
    private bool SplitTick(in Hit hit, bool heal)
    {
        if (Svc.Objects.SearchByEntityId(hit.Target) is not IBattleChara target) return false;
        sharers.Clear();
        var total = 0;
        foreach (var s in target.StatusList)
        {
            if (s.StatusId == 0 || StatusKind(s.StatusId) != (heal ? 2 : 1)) continue;
            total++;
            if (TryMember((uint)s.SourceId, 0, out var m)) sharers.Add((m.Name, s.StatusId));
        }
        if (total == 0) return false;
        var each = (double)hit.Amount / total; // other people's shares are dropped
        foreach (var (name, status) in sharers) Add(new Credit(hit.Time, name, heal ? MeterKind.Healing : MeterKind.Damage, each, AbilityTally.OverTime | status, false, false, (double)hit.Over / total));
        return true;
    }

    /// <summary>There is no DoT flag in the game data, so go by the English description.</summary>
    private sbyte StatusKind(uint id)
    {
        if (statusKinds.TryGetValue(id, out var kind)) return kind;
        var row = Svc.Data.GetExcelSheet<StatusSheet>(ClientLanguage.English).GetRowOrDefault(id);
        var text = row?.Description.ExtractText() ?? "";
        if (text.Contains("damage over time", StringComparison.OrdinalIgnoreCase)) kind = 1;
        else if (text.Contains("HP over time", StringComparison.OrdinalIgnoreCase) ||
                 text.Contains("regenerating HP", StringComparison.OrdinalIgnoreCase)) kind = 2;
        statusKinds[id] = kind;
        return kind;
    }

    private void Add(in Credit c)
    {
        if (!fighting) { pending.Add(c); return; }
        Add(current, c);
        Add(overall, c);
    }

    private MeterTally Tally(Dictionary<string, MeterTally> of, string name)
    {
        if (!of.TryGetValue(name, out var t)) of[name] = t = new MeterTally { Name = name };
        foreach (var m in members.Values)
            if (m.Name == name) { t.Job = m.Job; t.IsSelf = m.IsSelf; break; }
        return t;
    }

    private void Add(Dictionary<string, MeterTally> to, in Credit c)
    {
        var t = Tally(to, c.Name);
        var abilities = c.Type == MeterKind.Taken ? t.Hurts : t.Abilities;
        if (!abilities.TryGetValue(c.Ability, out var a)) abilities[c.Ability] = a = new AbilityTally { Key = c.Ability };
        if (c.Type == MeterKind.Healing)
        {
            t.Healing += c.Amount - c.Over;
            t.Overheal += c.Over;
            a.Healing += c.Amount - c.Over;
            a.Overheal += c.Over;
            a.HealHits++;
            if (c.Crit) a.HealCrits++;
        }
        else
        {
            if (c.Type == MeterKind.Taken) t.Taken += c.Amount; else t.Damage += c.Amount;
            a.Damage += c.Amount;
            a.DamageHits++;
            if (c.Crit) a.DamageCrits++;
            if (c.Direct) a.DamageDirects++;
        }
    }

    /// <summary>A fight begins with the party's first damage, once the party is in combat.</summary>
    private void TryStart(long now, bool inCombat)
    {
        if (pending.Count == 0) return;
        pending.RemoveAll(p => now - p.Time > PendingMs);
        if (!inCombat) return;
        var first = pending.FindIndex(p => p.Type == MeterKind.Damage);
        if (first < 0) return;

        current.Clear();
        fighting = true;
        start = pending[first].Time;
        lastCombat = now;
        // An enemy can hit first; healing from before the fight stays out.
        for (var i = 0; i < pending.Count; i++)
            if (i >= first || pending[i].Type == MeterKind.Taken) Add(pending[i]);
        pending.Clear();
    }

    private void EndFight()
    {
        if (!fighting) return;
        fighting = false;
        overallDoneMs += lastCombat - start;
    }
}
