using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMenu;

/// <summary>The open list, always hanging on the buttons.</summary>
internal sealed class PanelFrame : HudFrame
{
    private const float Icon = 32f, Gap = 4f, Pad = 7f, TitleH = 22f, SmallWidth = 15f;
    private const int Columns = 9, JobColumns = 7; // the names of the roles take the place of two icons
    private const float RoleGap = 4f;
    private readonly Menu menu;
    private readonly ButtonFrame button;
    private readonly Action<Group> pick;
    private readonly Action options;

    public PanelFrame(Configuration config, Menu menu, ButtonFrame button, Action<Group> pick, Action options)
        : base(config, "panel", "Menu", new Placement(1, -200f, -300f))
    {
        this.menu = menu;
        this.button = button;
        this.pick = pick;
        this.options = options;
    }

    private List<Entry> Entries => menu.Groups[(int)menu.Current];

    public override Vector2 Units
    {
        get
        {
            Arrange();
            return new(Pad * 2 + Columns * Icon + (Columns - 1) * Gap, TitleH + Pad * 2 + height);
        }
    }

    private readonly List<Vector2> places = new();
    private readonly List<(int Role, float Y)> labels = new();
    private float height;

    /// <summary>Where each icon goes, from the corner under the title. Jobs get a row per role.</summary>
    private void Arrange()
    {
        places.Clear();
        labels.Clear();
        var entries = Entries;
        var jobs = menu.Current == Group.Jobs;
        var (columns, left) = jobs ? (JobColumns, (Columns - JobColumns) * (Icon + Gap)) : (Columns, 0f);
        var (column, y) = (0, 0f);
        for (var i = 0; i < entries.Count; i++)
        {
            var next = jobs && (i == 0 || entries[i].Role != entries[i - 1].Role);
            if (i > 0 && (next || column == columns))
            {
                column = 0;
                y += Icon + Gap + (next ? RoleGap : 0f);
            }
            if (next) labels.Add((entries[i].Role, y));
            places.Add(new Vector2(left + column++ * (Icon + Gap), y));
        }
        height = y + Icon;
    }

    protected override bool ShouldShow => menu.Open && !Config.HiddenButtons.Contains((int)menu.Current);
    protected override bool OverWindows => true;
    protected override bool Interactive => true;

    // It always hangs on the buttons, so there is nothing to drag.
    public override bool DrawConditions() => !Config.Moving && base.DrawConditions();

    public override void PreDraw()
    {
        base.PreDraw();
        Flags &= ~ImGuiWindowFlags.NoBringToFrontOnFocus; // over the meter, not behind it
        var vp = ImGui.GetMainViewport();
        var size = Units * Theme.Scale;
        var half = button.Units * Theme.Scale * 0.5f;
        var c = button.CentrePx;
        // Over the buttons, or under them when they are in the upper half. To the left it is in line with their right end, to the right with their left end.
        var left = Config.Side == ListSide.Auto ? c.X > vp.Pos.X + vp.Size.X * 0.5f : Config.Side == ListSide.Left;
        var x = left ? c.X + half.X - size.X : button.LeftPx;
        var y = c.Y > vp.Pos.Y + vp.Size.Y * 0.5f ? c.Y - half.Y - Px(4) - size.Y : c.Y + half.Y + Px(4);
        x = Math.Clamp(x, vp.Pos.X, MathF.Max(vp.Pos.X, vp.Pos.X + vp.Size.X - size.X));
        y = Math.Clamp(y, vp.Pos.Y, MathF.Max(vp.Pos.Y, vp.Pos.Y + vp.Size.Y - size.Y));
        ImGui.SetNextWindowPos(new Vector2(MathF.Round(x), MathF.Round(y)), ImGuiCond.Always);
    }

    /// <summary>A job like in the game's own job list: gold symbol and gold edge on a rounded tile in the colour of the role.</summary>
    private static void JobTile(ImDrawListPtr dl, Entry e, Vector2 a, Vector2 b, bool over)
    {
        var round = Px(5f);
        var edge = MathF.Max(1f, MathF.Round(Px(1.25f)));
        var inset = new Vector2(edge);
        var tile = Names.TileColors[e.Role];
        dl.AddRectFilled(a, b, Theme.Col(0.05f, 0.04f, 0.03f, 1f), round);
        dl.AddRectFilled(a + inset, b - inset, Theme.Col(tile), round - edge);
        // A little light from above.
        dl.AddRectFilled(a + inset, new Vector2(b.X - edge, a.Y + (b.Y - a.Y) * 0.45f), Theme.Col(1f, 1f, 1f, 0.07f), round - edge, ImDrawFlags.RoundCornersTop);
        if (over) dl.AddRectFilled(a + inset, b - inset, Theme.Col(1f, 1f, 1f, 0.16f), round - edge);

        // The plain symbols of the jobs: 62000 + the job's number.
        var symbol = GameIcons.Get(62000 + e.Job);
        var pad = new Vector2(Px(2f));
        if (symbol != null) dl.AddImage(symbol.Handle, a + pad, b - pad);
        dl.AddRect(a, b, Theme.Col(Theme.Hex(over ? 0xFFE9B0u : 0xC9A764u)), round, ImDrawFlags.None, edge);
    }

    protected override void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        dl.AddRectFilled(min, max, Theme.Col(Theme.Dark, 0.94f));

        // Its name on top, like the title of a WoW window.
        var line = min.Y + MathF.Round(Px(TitleH));
        Theme.Text(dl, new Vector2(min.X + Px(Pad), (min.Y + line) * 0.5f), Names.Groups[(int)menu.Current], 12f, Theme.Gold);
        var small = new Vector2(Px(SmallWidth), line - min.Y);
        var corner = new Vector2(max.X - Px(Pad - 2f) - small.X, min.Y);
        if (SmallButton.Draw(dl, corner, small, Px(1), "##menu_options", SmallIcon.Cog, "Options")) options();
        corner.X -= small.X;
        if (SmallButton.Draw(dl, corner, small, Px(1), "##menu_add", SmallIcon.Plus, $"Pick what goes in {Names.Groups[(int)menu.Current]}")) pick(menu.Current);
        Theme.Text(dl, new Vector2(corner.X - Px(4f), (min.Y + line) * 0.5f), "Right-click to remove", 10f, Theme.White with { W = 0.45f }, 1f);
        var mouse = ImGui.GetMousePos();
        if (menu.Dragging && !GameWindows.MouseOver(true) && mouse.X >= min.X && mouse.Y >= min.Y && mouse.X < max.X && mouse.Y < max.Y)
        {
            menu.Over(menu.Current);
            dl.AddRectFilled(min, max, Theme.Col(1f, 1f, 1f, 0.06f));
        }
        dl.AddRectFilled(new Vector2(min.X, line - MathF.Max(1f, MathF.Round(Px(1f)))), new Vector2(max.X, line), Theme.Col(1f, 1f, 1f, 0.1f));

        var entries = Entries;
        if (entries.Count == 0)
            Theme.Text(dl, new Vector2((min.X + max.X) * 0.5f, min.Y + Px(TitleH + Pad + Icon * 0.5f)), "Press + to add something, or drag it here", 12f, Theme.White with { W = 0.6f }, 0.5f);

        Arrange();
        foreach (var (role, y) in labels)
            Theme.Text(dl, min + new Vector2(Px(Pad), Px(TitleH + Pad + y + Icon * 0.5f)), Names.Roles[role], 11.5f, Names.RoleColors[role] with { W = 0.9f });

        Entry? used = null;
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var a = min + new Vector2(MathF.Round(Px(Pad + places[i].X)), MathF.Round(Px(TitleH + Pad + places[i].Y)));
            var b = a + new Vector2(MathF.Round(Px(Icon)));
            if (ButtonFrame.Tile($"##menu_{e.Type}_{e.Id}", a, b, out var over) && !menu.JustDropped) used = e;
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                chosen = e;
                ImGui.OpenPopup(RemovePopup);
            }
            if (e.Job != 0)
            {
                JobTile(dl, e, a, b, over);
                if (over && e.Name.Length > 0) ImGui.SetTooltip(e.Name);
                continue;
            }
            Theme.Icon(dl, e.Icon, a, b, Theme.Col(Theme.White with { W = e.Count == "0" ? 0.4f : 1f }));
            if (over)
            {
                dl.AddRectFilled(a, b, Theme.Col(1f, 1f, 1f, 0.18f));
                if (e.Name.Length > 0) ImGui.SetTooltip(e.Name);
            }
            Theme.Border(dl, a, b);
            if (e.Count.Length > 0) Theme.Text(dl, new Vector2(b.X - Px(2), b.Y - Px(6)), e.Count, 11f, Theme.White, 1f);
        }
        Theme.Border(dl, min, max);
        RemoveMenu();
        if (used != null) menu.Use(used.Value);
    }

    private const string RemovePopup = "##menu_remove";
    private Entry? chosen;

    private void RemoveMenu()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Px(8f)));
        if (ImGui.BeginPopup(RemovePopup))
        {
            if (chosen is { } e)
            {
                if (e.Name.Length > 0) ImGui.TextDisabled(e.Name);
                if (ImGui.MenuItem($"Remove from {Names.Groups[(int)menu.Current]}"))
                {
                    menu.Remove(menu.Current, e.Type, e.Id);
                    chosen = null;
                }
            }
            ImGui.EndPopup();
        }
        ImGui.PopStyleVar();
    }
}
