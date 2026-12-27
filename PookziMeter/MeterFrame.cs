using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMeter;

/// <summary>One of the two lists. Its title opens a menu to pick what it shows.</summary>
internal sealed class MeterFrame : HudFrame
{
    private const float HeaderHeight = 20f, BarHeight = 24f, ButtonWidth = 15f;
    public const int FewestRows = 3, MostRows = 8, UsualRows = 5;
    private const long RefreshMs = 400;

    private struct Row
    {
        /// <summary>Key: the name as counted, for finding the abilities.</summary>
        public string Key, Name, Value;
        public bool IsSelf;
        public uint Job;
        public float Part;
    }

    // Shown while the lists are moved or tried out and nothing was counted yet.
    private static readonly (string Name, uint Job, double Total)[] Sample =
    {
        ("Rogue Example", 30, 5_415_900), ("Knight Example", 32, 5_062_900), ("You", 25, 4_410_300), ("Samurai Example", 34, 4_120_000),
        ("Summoner Example", 27, 3_540_000), ("Bard Example", 23, 2_930_000), ("Healer Example", 24, 1_754_000), ("Sage Example", 40, 1_310_000),
    };

    private readonly MeterData data;
    private readonly ActFeed act;
    private readonly bool second;
    private readonly string buttonId;
    private readonly Row[] rows = new Row[MostRows];
    private readonly List<MeterTally> sorted = new();
    private readonly Comparison<MeterTally> byAmount;
    private int rowCount;
    private string timer = "";
    private long nextRefresh;
    private bool sampleShown;
    private readonly MeterBreakdown breakdown = new();
    private readonly MeterMenu menu;
    /// <summary>Opens the settings.</summary>
    public Action? Options;

    public MeterFrame(Configuration config, MeterData data, ActFeed act, bool second, Placement place)
        : base(config, second ? "healing" : "damage", second ? "Second list" : "First list", place)
    {
        this.data = data;
        this.act = act;
        this.second = second;
        buttonId = "##" + FrameId;
        menu = new MeterMenu("##menu_" + FrameId);
        byAmount = (a, b) =>
        {
            var order = b.Amount(Shows).CompareTo(a.Amount(Shows));
            return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
        };
    }

    public override Vector2 Units => new(200f, HeaderHeight + BarHeight * Rows + 1f);
    protected override float Lift => BarHeight * (Rows - UsualRows) * 0.5f;
    protected override bool ShouldShow => (second ? Config.ShowHealing : Config.ShowDamage) && (Samples ||
        ((!Config.OnlyInDuty || MeterData.InDuty) && (!Config.OnlyInCombat || data.AroundFight) && (!Hidden || HasButton)));
    /// <summary>The buttons are on the last one.</summary>
    private bool HasButton => second || !Config.ShowHealing;
    private bool Hidden => Config.Hidden && !Samples;
    private int Rows => Math.Clamp(Config.Rows, FewestRows, MostRows);

    /// <summary>Takes the mouse only while it is over the title, so the rows stay click-through.</summary>
    protected override bool Interactive
    {
        get
        {
            var size = Units * Theme.Scale;
            var min = CentrePx - size * 0.5f;
            var m = ImGui.GetIO().MousePos;
            var left = Hidden ? min.X + size.X - Px(ButtonWidth) : min.X;
            return m.X >= left && m.X < min.X + size.X && m.Y >= min.Y && m.Y < min.Y + Px(HeaderHeight);
        }
    }

    private bool Samples => Config.Moving || Config.Trying;
    private bool Overall => second ? Config.HealingOverall : Config.DamageOverall;
    private MeterKind Shows => second ? Config.HealingKind : Config.DamageKind;
    public override string Label => Shows.Title();

    protected override void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        if (HasButton && !Samples) Buttons(dl, min, max);
        if (Hidden) return;
        if (!Config.Moving) Header(min, max);

        var now = Environment.TickCount64;
        if (now >= nextRefresh || sampleShown != Samples)
        {
            nextRefresh = now + RefreshMs;
            sampleShown = Samples;
            Refresh();
        }

        var y = min.Y + Px(HeaderHeight * 0.5f);
        var title = Shows.Title() + (Overall ? " Overall" : "");
        Theme.Text(dl, new Vector2(min.X + Px(3), y), title, 12, Theme.White);
        Arrow(dl, new Vector2(min.X + Px(11) + Theme.TextSize(title, 12).X, y));
        Theme.Text(dl, new Vector2(max.X - Px(HasButton ? ButtonWidth * 2 + 2 : 4), y), timer, 11, Theme.White, 1f);

        for (var i = 0; i < rowCount; i++)
        {
            ref readonly var r = ref rows[i];
            var a = new Vector2(min.X, min.Y + Px(HeaderHeight + BarHeight * i));
            var b = new Vector2(max.X, a.Y + Px(BarHeight));
            Theme.Bar(dl, a, b, r.Part, Theme.JobColor(r.Job), Theme.MeterBg);
            var mid = (a.Y + b.Y) * 0.5f;
            if (r.Job != 0)
                Theme.Icon(dl, 62000 + r.Job, new Vector2(a.X + Px(3), a.Y + Px(3)), new Vector2(a.X + Px(BarHeight - 3), b.Y - Px(3)), Theme.Col(1, 1, 1, 1));
            Theme.Text(dl, new Vector2(a.X + Px(BarHeight + 3), mid), r.Name, 12, Theme.White);
            Theme.Text(dl, new Vector2(b.X - Px(4), mid), r.Value, 12, Theme.White, 1f);
        }
        Hover(min, max);
    }

    /// <summary>The abilities of the row under the mouse. The mouse itself stays with the game.</summary>
    private void Hover(Vector2 min, Vector2 max)
    {
        var io = ImGui.GetIO();
        var m = io.MousePos;
        if (Config.Moving || io.WantCaptureMouse || m.X < min.X || m.X >= max.X || GameWindows.MouseOver()) return;
        // Turning the camera: the pointer is hidden.
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right)) return;
        var i = (int)MathF.Floor((m.Y - min.Y - Px(HeaderHeight)) / Px(BarHeight));
        if (i < 0 || i >= rowCount) return;
        ref readonly var r = ref rows[i];
        MeterTally? tally = null;
        foreach (var t in data.Tallies(Overall).Values)
            if (r.IsSelf ? t.IsSelf : !t.IsSelf && t.Name == r.Key) { tally = t; break; }
        breakdown.Draw(tally, r.Name, r.Value, r.Job, Shows, new Vector2((min.X + max.X) * 0.5f, min.Y));
    }

    private void Header(Vector2 min, Vector2 max)
    {
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton(buttonId, new Vector2(max.X - min.X - (HasButton ? Px(ButtonWidth * 2) : 0), Px(HeaderHeight)),
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Click to pick what this list shows");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Left) || ImGui.IsItemClicked(ImGuiMouseButton.Right)) menu.Open();

        var (kind, overall) = (Shows, Overall);
        if (!menu.Draw(min, new Vector2(max.X, min.Y + Px(HeaderHeight)), ref kind, ref overall, Clear)) return;
        if (second) (Config.HealingKind, Config.HealingOverall) = (kind, overall);
        else (Config.DamageKind, Config.DamageOverall) = (kind, overall);
        Config.Save();
        nextRefresh = 0;
    }

    private void Clear()
    {
        data.Reset();
        act.Reset();
    }

    /// <summary>The small buttons at the end of the title: the options, and hiding both lists or bringing them back.</summary>
    private void Buttons(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        var size = new Vector2(Px(ButtonWidth), Px(HeaderHeight));
        var a = new Vector2(max.X - size.X, min.Y);
        var hidden = Hidden;
        if (MeterButton.Draw(dl, a, size, Px(1), buttonId + "_hide", hidden ? MeterIcon.Plus : MeterIcon.Minus,
                hidden ? "Show the damage meter (/pmeter)" : "Hide the damage meter (/pmeter)")) Config.ToggleHidden();
        if (hidden) return;
        a.X -= size.X;
        if (MeterButton.Draw(dl, a, size, Px(1), buttonId + "_options", MeterIcon.Cog, "Options")) Options?.Invoke();
    }

    /// <summary>The small mark behind the title that says it opens a menu.</summary>
    private static void Arrow(ImDrawListPtr dl, Vector2 middle)
    {
        void Triangle(float grow, uint color) => dl.AddTriangleFilled(middle + new Vector2(-Px(3.5f) - grow, -Px(2) - grow * 0.6f),
            middle + new Vector2(Px(3.5f) + grow, -Px(2) - grow * 0.6f), middle + new Vector2(0, Px(2.5f) + grow), color);
        Triangle(Px(1.5f), Theme.Col(0, 0, 0, 0.9f));
        Triangle(0, Theme.Col(Theme.White));
    }

    private void Refresh()
    {
        rowCount = 0;
        sorted.Clear();
        var (overall, kind) = (Overall, Shows);
        double seconds;
        var fromAct = act.HasData;
        foreach (var t in (fromAct ? act.Tallies(overall) : data.Tallies(overall)).Values)
            if (t.Amount(kind) > 0) sorted.Add(t);

        if (sorted.Count == 0 && Samples)
        {
            seconds = 312;
            foreach (var s in Sample)
                sorted.Add(new MeterTally { Name = s.Name, Job = s.Job, Damage = s.Total, Healing = s.Total * 0.3, Taken = s.Total * 0.2, Overheal = s.Total * 0.1, Deaths = 1 });
        }
        else seconds = fromAct ? act.Seconds(overall) : data.Seconds(overall);

        timer = seconds > 0 ? $"{(int)seconds / 60}:{(int)seconds % 60:00}" : "";
        if (sorted.Count == 0) return;
        sorted.Sort(byAmount);

        // Below the last visible row? Then your row takes that place.
        var self = sorted.FindIndex(t => t.IsSelf);
        if (self >= Rows) sorted[Rows - 1] = sorted[self];

        var top = sorted[0].Amount(kind);
        rowCount = Math.Min(sorted.Count, Rows);
        for (var i = 0; i < rowCount; i++)
        {
            var t = sorted[i];
            var amount = t.Amount(kind);
            var value = kind switch
            {
                MeterKind.Deaths => $"{amount:0}",
                MeterKind.Overheal => $"{Theme.Short(amount)} | {100 * amount / (amount + t.Healing):0}%",
                _ => $"{Theme.Short(amount)} | {Theme.Short(amount / Math.Max(1, seconds))}",
            };
            var room = Units.X - BarHeight - 13f - Theme.TextSize(value, 12).X / Theme.Scale;
            rows[i] = new Row { Key = t.Name, IsSelf = t.IsSelf, Name = Fit(t.Name == "YOU" ? Svc.Objects.LocalPlayer?.Name.TextValue ?? "You" : t.Name, room), Value = value, Job = t.Job, Part = (float)(amount / top) };
        }
    }

    private static string Fit(string name, float units)
    {
        while (name.Length > 1 && Theme.TextSize(name, 12).X > Px(units)) name = name[..^1];
        return name.TrimEnd();
    }
}
