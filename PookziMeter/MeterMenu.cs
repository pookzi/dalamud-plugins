using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMeter;

/// <summary>The menu that opens from a list's title, to pick what the list shows.</summary>
internal sealed class MeterMenu
{
    private const float Width = 150f, RowHeight = 20f, Gap = 7f, Pad = 4f;
    private static readonly Vector4 Back = new(0.05f, 0.05f, 0.05f, 0.96f), Picked = new(1f, 0.82f, 0f, 1f);

    private readonly string id;
    private float y;

    public MeterMenu(string id) => this.id = id;

    public void Open() => ImGui.OpenPopup(id);

    /// <summary>Call every frame. min and max: the title that the menu hangs on. True when something was picked.</summary>
    public bool Draw(Vector2 min, Vector2 max, ref MeterKind kind, ref bool overall, Action clear)
    {
        var px = Theme.Px;
        var size = new Vector2(px(Width), px(Pad * 2 + RowHeight * (MeterKinds.All.Length + 3) + Gap * 2));
        var vp = ImGui.GetMainViewport();
        // Above the title, or below it when there is no room.
        var at = new Vector2(min.X, min.Y - px(4) - size.Y);
        if (at.Y < vp.Pos.Y) at.Y = max.Y + px(4);
        at = Vector2.Max(vp.Pos, Vector2.Min(at, vp.Pos + vp.Size - size));
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        if (!ImGui.BeginPopup(id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings)) return false;

        var changed = false;
        try
        {
            var dl = ImGui.GetWindowDrawList();
            dl.PushClipRect(vp.Pos, vp.Pos + vp.Size, false);
            dl.AddRectFilled(at, at + size, Theme.Col(Back));
            Theme.Border(dl, at, at + size);
            y = at.Y + px(Pad);
            foreach (var k in MeterKinds.All)
                if (Row(dl, at.X, k.Title(), k == kind)) { kind = k; changed = true; }
            Line(dl, at.X);
            if (Row(dl, at.X, "This fight", !overall)) { overall = false; changed = true; }
            if (Row(dl, at.X, "All fights", overall)) { overall = true; changed = true; }
            Line(dl, at.X);
            if (Row(dl, at.X, "Clear both lists", false)) { clear(); changed = true; }
            dl.PopClipRect();
            if (changed) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
        return changed;
    }

    private bool Row(ImDrawListPtr dl, float x, string text, bool picked)
    {
        var a = new Vector2(x, y);
        var b = new Vector2(x + Theme.Px(Width), y + Theme.Px(RowHeight));
        y = b.Y;
        ImGui.SetCursorScreenPos(a);
        var clicked = ImGui.InvisibleButton("##" + text, b - a);
        if (ImGui.IsItemHovered()) dl.AddRectFilled(a, b, Theme.Col(1f, 1f, 1f, 0.12f));
        Theme.Text(dl, new Vector2(a.X + Theme.Px(10), (a.Y + b.Y) * 0.5f), text, 12, picked ? Picked : Theme.White);
        return clicked;
    }

    private void Line(ImDrawListPtr dl, float x)
    {
        var at = MathF.Round(y + Theme.Px(Gap) * 0.5f);
        dl.AddRectFilled(new Vector2(x + Theme.Px(8), at), new Vector2(x + Theme.Px(Width - 8), at + 1), Theme.Col(1f, 1f, 1f, 0.2f));
        y += Theme.Px(Gap);
    }
}
