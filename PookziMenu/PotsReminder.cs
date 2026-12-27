using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FoodRow = Lumina.Excel.Sheets.ItemFood;
using ItemRow = Lumina.Excel.Sheets.Item;
using JobRow = Lumina.Excel.Sheets.ClassJob;

namespace PookziMenu;

/// <summary>A reminder to restock pots for the current job: on joining a party, when it fills up and on entering a high-end duty.</summary>
internal sealed class PotsReminder
{
    /// <summary>The status a pot gives; its item data has this number in the place where food has Well Fed.</summary>
    private const uint Medicated = 49;
    private const uint MedicineCategory = 44;
    private const uint Hq = 1_000_000;
    /// <summary>The newest grade and the one before it count; older ones are leftovers.</summary>
    private const int GradesThatCount = 2;
    private const int FullParty = 8;
    private const int TestSeconds = 15;
    private const long ShowMs = 60_000;
    /// <summary>A cross-world party is empty for a moment after a loading screen; only a longer gap means it was left.</summary>
    private const long GoneMs = 5000;
    private static readonly InventoryType[] Bags =
        { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 };

    private sealed record Pot(uint Item, uint Stat, uint Level, uint Icon, string Name);

    /// <summary>All pots by item number, read from the game once.</summary>
    private Dictionary<uint, Pot>? pots;
    private long nextRefresh, showUntil, testUntil, groupSeen;
    /// <summary>-1 until the party was looked at once, so a reload in a party is not a new party.</summary>
    private int group = -1;
    private uint duty, icon;
    private bool show;
    private string title = "", detail = "", reason = "none yet";

    private readonly Configuration config;

    public HudFrame Frame { get; }

    public PotsReminder(Configuration config)
    {
        this.config = config;
        Frame = new PotsFrame(this);
    }

    private int Low => Math.Clamp(config.PotsLow, 1, 50);

    /// <summary>Seconds left of the test, 0 when none runs.</summary>
    public long TestLeft => testUntil > Environment.TickCount64 ? (testUntil - Environment.TickCount64) / 1000 + 1 : 0;

    public void Test()
    {
        testUntil = TestLeft > 0 ? 0 : Environment.TickCount64 + TestSeconds * 1000;
        nextRefresh = 0;
    }

    /// <summary>Only runs while the HUD is on screen, so a reminder never runs out behind a loading screen or cutscene.</summary>
    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh) return;
        nextRefresh = now + 250;
        show = false;
        WatchDuty(now);
        WatchParty(now);

        // The test shows the first half without pots and the second half with a few left.
        if (testUntil > now)
        {
            var none = testUntil - now > TestSeconds * 500;
            var sample = TryJob(out var s) ? Count(s).Newest : null;
            Show(none ? 0 : Math.Min(3, Low), sample, null);
            return;
        }
        if (Svc.Condition[ConditionFlag.InCombat]) showUntil = 0;
        if (now >= showUntil || !TryJob(out var stat)) return;
        var (count, newest, best) = Count(stat);
        if (newest != null && count <= Low) Show(count, newest, best);
    }

    private void WatchDuty(long now)
    {
        var current = HardDuties.Current(config.OldDuties);
        if (current == duty) return;
        duty = current;
        if (current != 0) Remind(now, "entered a high-end duty");
    }

    private void WatchParty(long now)
    {
        // The duty finder makes parties too; those are not joined by hand.
        if (Svc.Condition[ConditionFlag.BoundByDuty]) return;
        var size = PartySize();
        if (size <= 1 && group > 1 && now - groupSeen < GoneMs) return;
        if (size > 1) groupSeen = now;
        var before = group;
        group = size;
        if (before < 0) return;
        if (before < FullParty && size >= FullParty) Remind(now, "the party is full");
        else if (before <= 1 && size > 1) Remind(now, "joined a party");
    }

    private void Remind(long now, string why)
    {
        reason = why;
        showUntil = now + ShowMs;
    }

    private static unsafe int PartySize()
    {
        var manager = GroupManager.Instance();
        if (manager != null && manager->MainGroup.MemberCount > 0) return manager->MainGroup.MemberCount;
        // A cross-world party outside a duty only exists here.
        var cross = InfoProxyCrossRealm.Instance();
        return cross != null && cross->IsCrossRealm && cross->LocalPlayerGroupIndex < cross->CrossRealmGroups.Length
            ? cross->CrossRealmGroups[cross->LocalPlayerGroupIndex].GroupMemberCount
            : 0;
    }

    /// <summary>The main stat of the current job, if it fights and is at the highest level.</summary>
    private static bool TryJob(out uint stat)
    {
        stat = 0;
        if (!Player.TryGet(out var job, out _) || Player.RealLevel(job) < HardDuties.MaxLevel) return false;
        stat = Svc.Data.GetExcelSheet<JobRow>().GetRowOrDefault(job)?.PrimaryStat ?? 0;
        return stat != 0;
    }

    /// <summary>How many good pots for this stat are in the bags, the newest pot there is, and the best one in the bags of any age.</summary>
    private unsafe (int Count, Pot? Newest, Pot? Best) Count(uint stat)
    {
        pots ??= ReadPots();
        var kinds = pots.Values.Where(p => p.Stat == stat).OrderByDescending(p => p.Level).ToList();
        if (kinds.Count == 0) return (0, null, null);
        var oldest = kinds.Select(p => p.Level).Distinct().Take(GradesThatCount).Last();

        var count = 0;
        Pot? best = null;
        var inventory = InventoryManager.Instance();
        if (inventory == null) return (0, null, null);
        foreach (var type in Bags)
        {
            var box = inventory->GetInventoryContainer(type);
            // Bags that are not there yet are not empty bags.
            if (box == null || !box->IsLoaded) return (0, null, null);
            for (var i = 0; i < box->Size; i++)
            {
                var slot = box->GetInventorySlot(i);
                if (slot == null || slot->Quantity <= 0 || !pots.TryGetValue(slot->ItemId % Hq, out var pot) || pot.Stat != stat) continue;
                if (pot.Level >= oldest) count += slot->Quantity;
                if (best == null || pot.Level > best.Level) best = pot;
            }
        }
        return (count, kinds[0], best);
    }

    private static Dictionary<uint, Pot> ReadPots()
    {
        var found = new Dictionary<uint, Pot>();
        var effects = Svc.Data.GetExcelSheet<FoodRow>();
        foreach (var row in Svc.Data.GetExcelSheet<ItemRow>())
        {
            if (row.ItemUICategory.RowId != MedicineCategory || row.ItemAction.ValueNullable is not { } action ||
                action.Data[0] != Medicated || effects.GetRowOrDefault(action.Data[1]) is not { } effect) continue;
            found[row.RowId] = new Pot(row.RowId, effect.Params[0].BaseParam.RowId, row.LevelItem.RowId, row.Icon, row.Name.ExtractText());
        }
        return found;
    }

    private void Show(int count, Pot? newest, Pot? best)
    {
        show = true;
        icon = (count > 0 ? best ?? newest : newest)?.Icon ?? 0;
        title = count == 0 ? "No pots!" : count == 1 ? "Only 1 pot left" : $"Only {count} pots left";
        detail = count == 0 && best != null ? $"Only old ones: {best.Name}" : (count > 0 ? best ?? newest : newest)?.Name ?? "";
    }

    private void Dismiss() => (show, showUntil, testUntil) = (false, 0, 0);

    private sealed class PotsFrame : ReminderFrame
    {
        private readonly PotsReminder piece;

        // Right above the food reminder.
        public PotsFrame(PotsReminder piece) : base(piece.config, "pots", "Pot reminder", new Placement(0, 0f, 308f)) => this.piece = piece;

        protected override Placement? Moved { get => Config.PotsPlace; set => Config.PotsPlace = value; }

        protected override bool ShouldShow
        {
            get
            {
                if (!Config.PotReminder) return false;
                piece.Refresh();
                return piece.show || Config.Moving;
            }
        }

        protected override bool Interactive => piece.show;

        protected override void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
        {
            var sample = Config.Moving && !piece.show;
            var pulse = 0.75f + 0.25f * MathF.Sin(Environment.TickCount64 % 2000 / 2000f * MathF.Tau);
            dl.AddRectFilled(min, max, Theme.Col(Theme.Dark, 0.85f));
            Theme.Border(dl, min, max);
            dl.AddRect(min, max, Theme.Col(Warning, pulse), 0f, ImDrawFlags.None, MathF.Max(1f, Px(2f)));

            var a = min + new Vector2(Px(8f));
            if (piece.icon != 0)
            {
                var corner = a + new Vector2(Px(36f));
                Theme.Icon(dl, piece.icon, a, corner, Theme.Col(Theme.White));
                Theme.Border(dl, a, corner);
            }
            var x = a.X + Px(46f);
            var room = max.X - x - Px(6f);
            Theme.Text(dl, new Vector2(x, min.Y + Px(18f)), sample ? "No pots!" : piece.title, 18, Warning, 0f, room);
            Theme.Text(dl, new Vector2(x, min.Y + Px(37f)), sample ? "Click to hide" : piece.detail, 13, Theme.White, 0f, room);

            if (Config.Moving || !piece.show) return;
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton("##pots", max - min)) piece.Dismiss();
            if (ImGui.IsItemHovered()) dl.AddRectFilled(min, max, Theme.Col(1f, 1f, 1f, 0.08f));
        }
    }
}
