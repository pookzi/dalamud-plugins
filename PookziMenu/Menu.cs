using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using SlotType = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;

namespace PookziMenu;

/// <summary>What is in each list. Jobs come from the gear sets, everything else is added by the user. Hotbars are never changed.</summary>
internal sealed unsafe class Menu : IDisposable
{
    private readonly Configuration config;
    private readonly DropWatcher drops;
    private long nextRead;

    public readonly List<Entry>[] Groups = new List<Entry>[Names.Groups.Length];
    public bool Open { get; private set; }
    /// <summary>The list that is open, or was open last.</summary>
    public Group Current { get; private set; }

    /// <summary>Something is being dragged in the game.</summary>
    public bool Dragging => drops.Dragging;
    /// <summary>The click that dropped something must not open or close a list as well.</summary>
    public bool JustDropped => drops.JustDropped;
    /// <summary>Shown over the buttons for a moment, e.g. when something can't be added.</summary>
    public string Notice => drops.Notice;

    public Menu(Configuration config)
    {
        this.config = config;
        for (var i = 0; i < Groups.Length; i++) Groups[i] = new List<Entry>();
        drops = new DropWatcher(this);
        Svc.Framework.Update += OnUpdate;
    }

    public void Dispose() => Svc.Framework.Update -= OnUpdate;

    /// <summary>A click on a button: opens its list, or closes it when it is the open one.</summary>
    public void Toggle(Group group)
    {
        Open = !Open || Current != group;
        Current = group;
        nextRead = 0;
    }

    /// <summary>The frames call this while the mouse holds something over a button or an open list.</summary>
    public void Over(Group group) => drops.Over(group);

    private void OnUpdate(IFramework _)
    {
        drops.Update();
        var now = Environment.TickCount64;
        if (now < nextRead) return;
        nextRead = now + (Open ? 500 : 3000);
        try { Read(); }
        catch (Exception ex)
        {
            nextRead = now + 30000;
            Svc.Log.Error(ex, "The menu could not be read, trying again in half a minute");
        }
    }

    private void Read()
    {
        foreach (var g in Groups) g.Clear();
        var module = RaptureHotbarModule.Instance();
        if (module == null || !module->ModuleReady) return;
        AddJobs();
        foreach (var m in config.Items)
        {
            var type = (SlotType)m.Type;
            if (m.Group < 0 || m.Group >= Groups.Length || Contains((Group)m.Group, type, m.Id) || Resolve(type, m.Id) is not { } look) continue;
            var job = m.Group == (int)Group.Jobs ? JobOf(type, m.Id) : 0;
            var (role, order) = job == 0 ? (Names.Roles.Length - 1, 0) : RoleOf(job);
            Groups[m.Group].Add(look with { Count = CountOf(type, m.Id), Role = role, Order = order, Job = job });
        }
        Groups[(int)Group.Jobs].Sort((a, b) => (a.Role, a.Order, a.Id).CompareTo((b.Role, b.Order, b.Id)));
    }

    /// <summary>The first gear set of every job.</summary>
    private void AddJobs()
    {
        var seen = new HashSet<uint>();
        foreach (var (id, job, name) in GearSets())
        {
            if (!seen.Add(job) || config.HiddenJobs.Contains(job)) continue;
            var (role, order) = RoleOf(job);
            Groups[(int)Group.Jobs].Add(new Entry(SlotType.GearSet, id, 0, name, "", role, order, job));
        }
    }

    public static List<(uint Id, uint Job, string Name)> GearSets()
    {
        var result = new List<(uint, uint, string)>();
        var sets = RaptureGearsetModule.Instance();
        if (sets == null) return result;
        for (var id = 0; id < 100; id++)
        {
            if (!sets->IsValidGearset(id)) continue;
            var set = sets->GetGearset(id);
            if (set != null && set->ClassJob != 0) result.Add(((uint)id, set->ClassJob, set->NameString));
        }
        return result;
    }

    private static uint JobOf(SlotType type, uint id)
    {
        if (type == SlotType.ClassJob) return id;
        if (type == SlotType.GearSet)
            foreach (var set in GearSets())
                if (set.Id == id) return set.Job;
        return 0;
    }

    /// <summary>True for the gear set that stands for its job without being added.</summary>
    private static bool IsFirstOf(uint job, SlotType type, uint id) =>
        job != 0 && type == SlotType.GearSet && GearSets().Find(s => s.Job == job).Id == id;

    /// <summary>The row (index in Names.Roles) a job belongs in, and its place there.</summary>
    private static (int Role, int Order) RoleOf(uint job)
    {
        if (!Svc.Data.GetExcelSheet<ClassJob>().TryGetRow(job, out var row)) return (Names.Roles.Length - 1, 0);
        const int intelligence = 4;
        var role = row.Role switch
        {
            1 => 0,
            2 => 1,
            3 => row.PrimaryStat == intelligence ? 3 : 2,
            4 => 4,
            _ => job is >= 8 and <= 15 ? 5 : job is >= 16 and <= 18 ? 6 : Names.Roles.Length - 1,
        };
        return (role, row.UIPriority);
    }

    /// <summary>Lets the game fill its spare hotbar slot, which gives the icon and name, and turns a place in the bags into the item that lies there.</summary>
    public static Entry? Resolve(SlotType type, uint id)
    {
        var module = RaptureHotbarModule.Instance();
        if (module == null || !module->ModuleReady) return null;
        var spare = &module->ScratchSlot;
        spare->Set(type, id);
        Entry? result = null;
        if (spare->CommandType != SlotType.Empty && !(spare->CommandType is SlotType.InventoryItem or SlotType.KeyItem or SlotType.Crystal))
        {
            if (spare->IconId == 0) spare->LoadIconId();
            var icon = spare->IconId;
            if (icon == 0) icon = (uint)Math.Max(0, spare->GetIconIdForSlot(spare->CommandType, spare->CommandId));
            result = new Entry(spare->CommandType, spare->CommandId, icon, spare->PopUpHelp.AsDalamudSeString().TextValue, "");
        }
        spare->Clear();
        return result is { Icon: 0 } ? null : result;
    }

    private static string CountOf(SlotType type, uint id)
    {
        var bags = InventoryManager.Instance();
        if (type != SlotType.Item || bags == null) return "";
        var hq = id is >= 1_000_000 and < 2_000_000;
        return bags->GetInventoryItemCount(hq ? id - 1_000_000 : id, hq).ToString();
    }

    public bool Contains(Group group, SlotType type, uint id) => Groups[(int)group].Exists(e => e.Type == type && e.Id == id);

    /// <summary>Puts something in a list, and takes it out of the one it was in.</summary>
    public void Add(Group group, SlotType type, uint id)
    {
        config.Items.RemoveAll(m => m.Type == (byte)type && m.Id == id);
        var job = group == Group.Jobs ? JobOf(type, id) : 0;
        if (IsFirstOf(job, type, id)) config.HiddenJobs.Remove(job);
        else config.Items.Add(new MenuItem { Type = (byte)type, Id = id, Group = (int)group });
        config.Save();
        Read();
    }

    /// <summary>Takes something out of a list. Gear sets and hotbars themselves stay as they are.</summary>
    public void Remove(Group group, SlotType type, uint id)
    {
        config.Items.RemoveAll(m => m.Type == (byte)type && m.Id == id && m.Group == (int)group);
        var job = group == Group.Jobs ? JobOf(type, id) : 0;
        if (IsFirstOf(job, type, id) && !config.HiddenJobs.Contains(job)) config.HiddenJobs.Add(job);
        config.Save();
        Read();
    }

    /// <summary>Opens the list something was just dropped in.</summary>
    public void Show(Group group)
    {
        Current = group;
        Open = true;
    }

    /// <summary>The same as clicking it on a hotbar.</summary>
    public void Use(Entry entry)
    {
        nextRead = 0;
        if (!config.StayAll && !(Current == Group.Emotes && config.StayEmotes)) Open = false;
        if (entry.Type == SlotType.GearSet)
        {
            var sets = RaptureGearsetModule.Instance();
            if (sets != null && sets->IsValidGearset((int)entry.Id)) sets->EquipGearset((int)entry.Id);
            return;
        }
        var module = RaptureHotbarModule.Instance();
        if (module == null || !module->ModuleReady) return;
        // The game's own spare slot, only filled for this one click.
        var spare = &module->ScratchSlot;
        spare->Set(entry.Type, entry.Id);
        if (!spare->IsEmpty) module->ExecuteSlot(spare);
        spare->Clear();
    }
}
