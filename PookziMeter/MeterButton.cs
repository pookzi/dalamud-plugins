using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMeter;

internal enum MeterIcon { Minus, Plus, Cog }

/// <summary>The small square buttons at the end of a list's title.</summary>
internal static class MeterButton
{
    private const int Teeth = 8, Fine = 6;

    private static float[] cog = [];
    private static int cogSize;

    /// <summary>One button in the given space; unit is how many pixels one unit of the interface has. True when it was clicked.</summary>
    public static bool Draw(ImDrawListPtr dl, Vector2 min, Vector2 size, float unit, string id, MeterIcon icon, string tip)
    {
        ImGui.SetCursorScreenPos(min);
        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered) ImGui.SetTooltip(tip);

        var middle = new Vector2(MathF.Round(min.X + size.X * 0.5f), MathF.Round(min.Y + size.Y * 0.5f));
        var alpha = hovered ? 1f : 0.55f;
        var half = new Vector2(MathF.Round(6 * unit));
        dl.AddRectFilled(middle - half, middle + half, Theme.Col(0.05f, 0.05f, 0.05f, 0.9f * alpha));
        dl.AddRect(middle - half, middle + half, Theme.Col(0, 0, 0, alpha));
        if (icon == MeterIcon.Cog)
        {
            Cog(dl, middle, (int)half.X - 1, alpha);
            return clicked;
        }

        var (length, thick) = (MathF.Round(3.5f * unit), MathF.Max(1f, MathF.Round(0.75f * unit)));
        var white = Theme.Col(1, 1, 1, alpha);
        dl.AddRectFilled(middle - new Vector2(length, thick), middle + new Vector2(length, thick), white);
        if (icon == MeterIcon.Plus) dl.AddRectFilled(middle - new Vector2(thick, length), middle + new Vector2(thick, length), white);
        return clicked;
    }

    /// <summary>Drawn pixel by pixel, because ImGui's own shapes have steps at this size.</summary>
    private static void Cog(ImDrawListPtr dl, Vector2 middle, int radius, float alpha)
    {
        if (radius < 1) return;
        if (cogSize != radius) (cog, cogSize) = (PaintCog(radius), radius);
        var side = radius * 2;
        for (var i = 0; i < cog.Length; i++)
        {
            if (cog[i] <= 0) continue;
            var a = middle + new Vector2(i % side - radius, i / side - radius);
            dl.AddRectFilled(a, a + Vector2.One, Theme.Col(1, 1, 1, alpha * cog[i]));
        }
    }

    /// <summary>How much of each pixel the cog wheel covers.</summary>
    private static float[] PaintCog(int radius)
    {
        var side = radius * 2;
        var cover = new float[side * side];
        for (var y = 0; y < side * Fine; y++)
        for (var x = 0; x < side * Fine; x++)
        {
            var p = new Vector2((x + 0.5f) / Fine - radius, (y + 0.5f) / Fine - radius) / radius;
            var far = p.Length();
            var tooth = MathF.Cos(MathF.Atan2(p.Y, p.X) * Teeth) > 0;
            if (far > 0.32f && far < (tooth ? 0.98f : 0.7f)) cover[y / Fine * side + x / Fine] += 1f / (Fine * Fine);
        }
        return cover;
    }
}
