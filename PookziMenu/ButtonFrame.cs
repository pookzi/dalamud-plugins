using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace PookziMenu;

/// <summary>The row of buttons. Without the ones that are switched off, the rest moves up to the right.</summary>
internal sealed class ButtonFrame : HudFrame
{
    private const float Side = 36f, Gap = 4f;
    /// <summary>Room for the name under a button, none when the names are off.</summary>
    private float LabelH => Config.HideNames ? 0f : 12f;
    private static readonly int Count = Names.Groups.Length;
    /// <summary>By group. Jobs has the symbol of the job you are on.</summary>
    private static readonly FontAwesomeIcon[] Symbols =
    {
        FontAwesomeIcon.UserShield, FontAwesomeIcon.Smile, FontAwesomeIcon.Horse, FontAwesomeIcon.Flask, FontAwesomeIcon.MapMarkerAlt, FontAwesomeIcon.EllipsisH,
    };
    private static readonly string[] Tips = { "Jobs", "Emotes", "Mounts and minions", "Items", "Teleport and Return", "Everything else" };
    private readonly Menu menu;

    // Right edge of the screen, just above the game's bags.
    public static Placement UsualPlace => new(1, -124f, -329f);

    public ButtonFrame(Configuration config, Menu menu, Placement place)
        : base(config, "buttons", "Menu buttons", place) => this.menu = menu;

    public override Vector2 Units => new(Count * Side + (Count - 1) * Gap, Side + LabelH);

    private bool Shown(int group) => !Config.HiddenButtons.Contains(group);

    /// <summary>The button's left top corner, counted from the right so that no gaps are left.</summary>
    private Vector2 Corner(Vector2 max, int group)
    {
        var after = 0;
        for (var i = group + 1; i < Count; i++) if (Shown(i)) after++;
        return new Vector2(MathF.Round(max.X - Px(Side + after * (Side + Gap))), MathF.Round(max.Y - Px(Side + LabelH)));
    }

    /// <summary>The left end of the buttons that are there, in pixels.</summary>
    public float LeftPx
    {
        get
        {
            var buttons = 0;
            for (var i = 0; i < Count; i++) if (Shown(i)) buttons++;
            return CentrePx.X + Units.X * Theme.Scale * 0.5f - Px(Math.Max(1, buttons) * (Side + Gap) - Gap);
        }
    }

    // Between and beside the buttons the mouse belongs to the game.
    protected override bool Interactive
    {
        get
        {
            var mouse = ImGui.GetMousePos();
            var max = CentrePx + Units * Theme.Scale * 0.5f;
            for (var i = 0; i < Count; i++)
            {
                if (!Shown(i)) continue;
                var a = Corner(max, i);
                if (mouse.X >= a.X - 1f && mouse.Y >= a.Y - 1f && mouse.X <= a.X + Px(Side) + 1f && mouse.Y <= a.Y + Px(Side) + 1f) return true;
            }
            return false;
        }
    }

    protected override void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        var mouse = ImGui.GetMousePos();
        var holding = !Config.Moving && menu.Dragging && !GameWindows.MouseOver(false);
        if (menu.Notice.Length > 0) Theme.Text(dl, new Vector2(max.X, min.Y - Px(8f)), menu.Notice, 12f, Theme.Gold, 1f);
        for (var i = 0; i < Count; i++)
        {
            if (!Shown(i)) continue;
            var a = Corner(max, i);
            var b = a + new Vector2(MathF.Round(Px(Side)));
            var hover = false;
            if (!Config.Moving && Tile($"##menu_open{i}", a, b, out hover) && !menu.JustDropped) menu.Toggle((Group)i);
            var drop = holding && mouse.X >= a.X && mouse.Y >= a.Y && mouse.X < b.X && mouse.Y < b.Y;
            if (drop) menu.Over((Group)i);
            var open = menu.Open && (int)menu.Current == i;
            dl.AddRectFilled(a, b, Theme.Col(Theme.Dark, 0.92f));
            if (hover || open || drop) dl.AddRectFilled(a, b, Theme.Col(1f, 1f, 1f, drop ? 0.25f : 0.12f));

            var color = open ? Theme.Gold : Theme.White;
            var job = i == (int)Group.Jobs ? Svc.Objects.LocalPlayer?.ClassJob.RowId ?? 0 : 0;
            var tint = Theme.Col(color with { W = hover || open ? 1f : 0.85f });
            // The jobs' symbols are thin lines, so they are a little larger than the others.
            if (job == 0 || !FlatIcon.Draw(dl, 62000 + job, (a + b) * 0.5f, (int)MathF.Round(Px(22f)), tint))
                Symbol(dl, Symbols[i], (a + b) * 0.5f, Px(18f), tint);

            Theme.Border(dl, a, b);
            if (!Config.HideNames) Theme.Text(dl, new Vector2((a.X + b.X) * 0.5f, b.Y + Px(LabelH * 0.5f + 1f)), Names.Groups[i], 10f, color, 0.5f);
            if (holding) dl.AddRect(a, b, Theme.Col(Theme.Gold with { W = drop ? 1f : 0.6f }), 0f, ImDrawFlags.None, MathF.Max(1f, Px(drop ? 2f : 1f)));
            if (drop) ImGui.SetTooltip($"Drop it here to add it to {Names.Groups[i]}");
            else if (hover) ImGui.SetTooltip(Tips[i]);
        }
    }

    /// <summary>Takes the mouse there; returns true when clicked.</summary>
    internal static bool Tile(string id, Vector2 min, Vector2 max, out bool hover)
    {
        ImGui.SetCursorScreenPos(min);
        var clicked = ImGui.InvisibleButton(id, Vector2.Max(max - min, Vector2.One));
        hover = ImGui.IsItemHovered();
        return clicked;
    }

    private static void Symbol(ImDrawListPtr dl, FontAwesomeIcon icon, Vector2 centre, float size, uint color)
    {
        var font = UiBuilder.IconFont;
        var text = icon.ToIconString();
        ImGui.PushFont(font);
        var drawn = ImGui.CalcTextSize(text) * (size / ImGui.GetFontSize());
        ImGui.PopFont();
        dl.AddText(font, size, centre - drawn * 0.5f, color, text);
    }
}
