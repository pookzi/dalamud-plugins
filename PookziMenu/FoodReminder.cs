using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FoodRow = Lumina.Excel.Sheets.ItemFood;
using ItemRow = Lumina.Excel.Sheets.Item;
using StatusRow = Lumina.Excel.Sheets.Status;

namespace PookziMenu;

/// <summary>A reminder in high-end duties when there is no food, or when it is about to run out. A click eats from the bags.</summary>
internal sealed class FoodReminder
{
    private const uint WellFed = 48;
    private const int TestSeconds = 15;
    /// <summary>After a loading screen the statuses arrive a moment later than the character.</summary>
    private const long MissingMs = 4000;
    /// <summary>High quality items are known to the game as their number + 1,000,000, and their food status as its row + 10,000.</summary>
    private const uint Hq = 1_000_000;
    private const ushort HqStatus = 10_000;
    private const uint Vitality = 3;
    private static readonly InventoryType[] Bags =
        { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 };

    /// <summary>What an item does when eaten: its food row, and whether it is meant for fighting.</summary>
    private sealed record Info(uint Row, bool ForFights, uint Level, uint Icon, string Name);

    private readonly record struct Food(uint Key, Info Info, int Count);

    private readonly Dictionary<uint, Info?> infos = new();
    private readonly List<Food> bag = new();
    private Food? choice;
    private float lastLeft = -1f;
    private ushort lastParam;
    private long messageUntil;
    private string message = "";

    private readonly Configuration config;
    private uint icon;
    private long nextRefresh, missingSince, testUntil;
    private bool show;
    private string title = "", detail = "";

    public HudFrame Frame { get; }

    public FoodReminder(Configuration config)
    {
        this.config = config;
        Frame = new FoodFrame(this);
    }

    private float Minutes => Math.Clamp(config.FoodMinutes, 1, 30);

    /// <summary>Seconds left of the test, 0 when none runs.</summary>
    public long TestLeft => testUntil > Environment.TickCount64 ? (testUntil - Environment.TickCount64) / 1000 + 1 : 0;

    public void Test()
    {
        testUntil = TestLeft > 0 ? 0 : Environment.TickCount64 + TestSeconds * 1000;
        nextRefresh = 0;
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (now < nextRefresh) return;
        nextRefresh = now + 250;
        show = false;
        Watch(now);

        // The test shows the first half without food and the second half with food that runs out.
        if (testUntil > now)
        {
            if (testUntil - now > TestSeconds * 500) SetMissing();
            else SetEnding(Minutes * 60f - 30f);
            return;
        }
        if (HardDuties.Current(config.OldDuties) == 0 || Svc.Objects.LocalPlayer == null) return;
        if (missingSince != 0)
        {
            if (now - missingSince >= MissingMs) SetMissing();
        }
        else if (lastLeft > 0f && lastLeft <= Minutes * 60f) SetEnding(lastLeft);
    }

    /// <summary>Follows the food status everywhere, and remembers per job what was eaten.</summary>
    private void Watch(long now)
    {
        if (Svc.Objects.LocalPlayer is not { } me) return;
        foreach (var s in me.StatusList)
        {
            if (s.StatusId != WellFed) continue;
            missingSince = 0;
            // The game stores a time as negative until the server has confirmed it.
            var left = MathF.Abs(s.RemainingTime);
            // Only a time that goes up is a meal; food that was already on may be from another job.
            var ate = lastLeft >= 0f && left > lastLeft + 5f;
            lastLeft = left;
            lastParam = s.Param;
            if (ate) Remember(s.Param);
            return;
        }
        if (missingSince == 0) missingSince = now;
        if (now - missingSince >= MissingMs) lastLeft = 0f;
    }

    private static uint Job => Player.TryGet(out var job, out _) ? job : 0;

    private void Remember(ushort param)
    {
        ReadBags();
        // The last one of a stack is gone by now; the choice made for the click still stands then.
        foreach (var f in bag)
            if (Matches(f, param)) { Choose(f.Key); return; }
    }

    private static bool Matches(in Food f, ushort param) => param != 0 && f.Info.Row == param % HqStatus && f.Key >= Hq == param >= HqStatus;

    private void Choose(uint key)
    {
        if (config.LastFood.TryGetValue(Job, out var old) && old == key) return;
        config.LastFood[Job] = key;
        config.Save();
    }

    private unsafe void ReadBags()
    {
        bag.Clear();
        var inventory = InventoryManager.Instance();
        if (inventory == null) return;
        foreach (var type in Bags)
        {
            var box = inventory->GetInventoryContainer(type);
            if (box == null || !box->IsLoaded) continue;
            for (var i = 0; i < box->Size; i++)
            {
                var slot = box->GetInventorySlot(i);
                if (slot == null || slot->ItemId == 0 || slot->Quantity <= 0 || GetInfo(slot->ItemId) is not { } info) continue;
                var key = slot->ItemId + (slot->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality) ? Hq : 0);
                var at = bag.FindIndex(f => f.Key == key);
                if (at < 0) bag.Add(new Food(key, info, slot->Quantity));
                else bag[at] = bag[at] with { Count = bag[at].Count + slot->Quantity };
            }
        }
        // The best guess first: food for fighting, then the newest, then high quality.
        bag.Sort((a, b) =>
        {
            var c = b.Info.ForFights.CompareTo(a.Info.ForFights);
            if (c == 0) c = b.Info.Level.CompareTo(a.Info.Level);
            return c != 0 ? c : b.Key.CompareTo(a.Key);
        });
    }

    /// <summary>What a click eats: what this job ate last, else the food that is on now, else the best in the bags.</summary>
    private void Pick()
    {
        ReadBags();
        choice = bag.Count > 0 ? bag[0] : null;
        var saved = config.LastFood.GetValueOrDefault(Job);
        foreach (var f in bag)
            if (saved != 0 ? f.Key == saved : Matches(f, lastParam)) choice = f;
    }

    private Info? GetInfo(uint item)
    {
        if (infos.TryGetValue(item, out var info)) return info;
        if (Svc.Data.GetExcelSheet<ItemRow>().GetRowOrDefault(item) is { } row && row.ItemUICategory.RowId is 45 or 46 &&
            row.ItemAction.ValueNullable is { } action && action.Data[0] == WellFed &&
            Svc.Data.GetExcelSheet<FoodRow>().GetRowOrDefault(action.Data[1]) is { } food)
        {
            var fights = false;
            foreach (var p in food.Params) fights |= p.BaseParam.RowId == Vitality;
            info = new Info(action.Data[1], fights, row.LevelItem.RowId, row.Icon, row.Name.ExtractText());
        }
        return infos[item] = info;
    }

    private void Next()
    {
        if (choice is not { } now || bag.Count < 2) return;
        Choose(bag[(bag.FindIndex(f => f.Key == now.Key) + 1) % bag.Count].Key);
        nextRefresh = 0;
    }

    /// <summary>One click, one meal: the same as pressing the food on a hotbar. The game itself says so when it isn't allowed.</summary>
    private void Eat()
    {
        if (choice is not { } food || messageUntil > Environment.TickCount64) return;
        Say("Eating...", 4000);
        Svc.Framework.RunOnFrameworkThread(() =>
        {
            try { if (!Use(food.Key)) Say("Can't eat right now", 1500); }
            catch (Exception ex)
            {
                Say("Eating failed", 1500);
                Svc.Log.Error(ex, "food reminder: could not eat");
            }
        });
    }

    private static unsafe bool Use(uint key)
    {
        var actions = ActionManager.Instance();
        // 0xFFFF: from any slot, as a hotbar does.
        return actions != null && actions->UseAction(ActionType.Item, key, 0xE0000000, 0xFFFF);
    }

    private void Say(string text, long ms)
    {
        message = text;
        messageUntil = Environment.TickCount64 + ms;
    }

    private void SetMissing() => Show("No food!");

    private void SetEnding(float seconds) => Show(seconds >= 60f ? $"Food: {(int)(seconds / 60f)} min left" : $"Food: {(int)seconds} s left");

    private void Show(string text)
    {
        show = true;
        title = text;
        Pick();
        detail = choice is { } f ? $"Click to eat {f.Info.Name}{(f.Key >= Hq ? " HQ" : "")}" : "None in your bags";
    }

    private uint Icon => icon != 0 ? icon : icon = Svc.Data.GetExcelSheet<StatusRow>().GetRowOrDefault(WellFed)?.Icon ?? 0;

    private sealed class FoodFrame : ReminderFrame
    {
        private readonly FoodReminder piece;

        public FoodFrame(FoodReminder piece) : base(piece.config, "food", "Food reminder", new Placement(0, 0f, 250f)) => this.piece = piece;

        protected override Placement? Moved { get => Config.FoodPlace; set => Config.FoodPlace = value; }

        protected override bool ShouldShow
        {
            get
            {
                if (!Config.FoodReminder) return false;
                piece.Refresh();
                return piece.show || Config.Moving;
            }
        }

        // Without food in the bags there is nothing to click, so the mouse goes through.
        protected override bool Interactive => piece.show && piece.choice != null;

        protected override void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
        {
            var sample = Config.Moving && !piece.show;
            // Calm during a fight, a slow pulse before it.
            var fighting = Svc.Condition[ConditionFlag.InCombat];
            var pulse = fighting ? 0.5f : 0.75f + 0.25f * MathF.Sin(Environment.TickCount64 % 2000 / 2000f * MathF.Tau);

            dl.AddRectFilled(min, max, Theme.Col(Theme.Dark, fighting ? 0.5f : 0.85f));
            Theme.Border(dl, min, max);
            dl.AddRect(min, max, Theme.Col(Warning, pulse), 0f, ImDrawFlags.None, MathF.Max(1f, Px(2f)));

            var a = min + new Vector2(Px(8f));
            var size = Px(36f);
            if (piece.choice is { } food && !sample)
            {
                Theme.Icon(dl, food.Info.Icon, a, a + new Vector2(size), Theme.Col(Theme.White));
                Theme.Border(dl, a, a + new Vector2(size));
                Theme.Text(dl, a + new Vector2(size - Px(1f), size - Px(7f)), food.Count.ToString(), 13, Theme.White, 1f);
            }
            else Theme.StatusIcon(dl, piece.Icon, a, a + new Vector2(size));
            var x = a.X + size + Px(10f);
            var room = max.X - x - Px(6f);
            Theme.Text(dl, new Vector2(x, min.Y + Px(18f)), sample ? "No food!" : piece.title, 18, Warning, 0f, room);
            Theme.Text(dl, new Vector2(x, min.Y + Px(37f)), sample ? "Click to eat" : piece.messageUntil > Environment.TickCount64 ? piece.message : piece.detail, 13, Theme.White, 0f, room);

            if (Config.Moving || !Interactive) return;
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton("##eat", max - min)) piece.Eat();
            if (!ImGui.IsItemHovered()) return;
            dl.AddRectFilled(min, max, Theme.Col(1f, 1f, 1f, 0.08f));
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) piece.Next();
        }
    }
}
