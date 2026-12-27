using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMenu;

/// <summary>The look: dark backgrounds, black shadow borders and outlined text.</summary>
internal static class Theme
{
    // Slight zoom on icons, so their beveled edge is cut off.
    private static readonly Vector2 UvMin = new(0.07f, 0.07f);
    private static readonly Vector2 UvMax = new(0.93f, 0.93f);

    /// <summary>From the settings.</summary>
    public static float UserScale = 1f;

    /// <summary>Screen pixels per unit; the screen is always 1080 units high.</summary>
    public static float Scale => MathF.Max(0.1f, ImGui.GetMainViewport().Size.Y / 1080f * UserScale);
    public static float Px(float units) => units * Scale;

    public static readonly Vector4 White = new(1f, 1f, 1f, 1f);
    public static readonly Vector4 Dark = new(0.108f, 0.108f, 0.108f, 1f);
    public static readonly Vector4 Gold = new(1f, 0.82f, 0f, 1f);

    public static uint Col(float r, float g, float b, float a) =>
        ImGui.ColorConvertFloat4ToU32(new Vector4(r, g, b, a));

    public static uint Col(Vector4 c, float alphaMul = 1f) =>
        ImGui.ColorConvertFloat4ToU32(c with { W = c.W * alphaMul });

    public static void Icon(ImDrawListPtr dl, uint iconId, Vector2 min, Vector2 max, uint tint)
    {
        var tex = GameIcons.Get(iconId);
        if (tex == null)
        {
            dl.AddRectFilled(min, max, Col(0.1f, 0.1f, 0.1f, 1f));
            return;
        }
        dl.AddImage(tex.Handle, min, max, UvMin, UvMax, tint);
    }

    /// <summary>Status icons are tall with a clear margin, so they are cut to fit a square.</summary>
    public static void StatusIcon(ImDrawListPtr dl, uint iconId, Vector2 min, Vector2 max)
    {
        var tex = GameIcons.Get(iconId);
        if (tex == null) dl.AddRectFilled(min, max, Col(0.1f, 0.1f, 0.1f, 1f));
        else dl.AddImage(tex.Handle, min, max, new Vector2(0.15f, 0.2375f), new Vector2(0.85f, 0.7625f), Col(White));
        Border(dl, min, max);
    }

    private static void OutlinedText(ImDrawListPtr dl, Vector2 pos, string text, float fontSize, uint color, float alpha)
    {
        var font = ImGui.GetFont();
        var outline = Col(0f, 0f, 0f, 0.9f * alpha);
        // Whole pixels, so the outline is as wide on every side and stays sharp.
        var o = MathF.Max(1f, MathF.Round(fontSize / 14f));
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        {
            if (dx == 0 && dy == 0) continue;
            dl.AddText(font, fontSize, pos + new Vector2(dx * o, dy * o), outline, text);
        }
        dl.AddText(font, fontSize, pos, color, text);
    }

    private static Vector2 Measure(string text, float fontSize) =>
        ImGui.CalcTextSize(text) * (fontSize / ImGui.GetFontSize());

    public static Vector2 TextSize(string text, float units)
    {
        var px = MathF.Round(Px(units));
        using var _ = Fonts.Push(px, text);
        return Measure(text, px);
    }

    /// <summary>Outlined text. pos.Y is the vertical centre; align 0 = left, 0.5 = centre, 1 = right of pos.X. Size in units.</summary>
    public static void Text(ImDrawListPtr dl, Vector2 pos, string text, float units, Vector4 color, float align = 0f, float maxWidthPx = 0f)
    {
        if (string.IsNullOrEmpty(text)) return;
        var px = MathF.Round(Px(units));
        using var _ = Fonts.Push(px, text);
        var size = Measure(text, px);
        while (maxWidthPx > 0 && size.X > maxWidthPx && text.Length > 1)
        {
            text = text[..^1];
            size = Measure(text, px);
        }
        OutlinedText(dl, new Vector2(MathF.Round(pos.X - size.X * align), MathF.Round(pos.Y - size.Y * 0.5f)), text, px,
            Col(color), color.W);
    }

    /// <summary>A 1 px black line with a soft dark edge outside it.</summary>
    public static void Border(ImDrawListPtr dl, Vector2 min, Vector2 max, float alpha = 1f)
    {
        var steps = Math.Max(2, (int)Px(3));
        for (var i = steps; i >= 1; i--)
            dl.AddRect(min - new Vector2(i), max + new Vector2(i), Col(0, 0, 0, 0.55f * alpha * (1f - (i - 1f) / steps)), i);
        dl.AddRect(min, max, Col(0, 0, 0, alpha));
    }

    public static Vector4 Hex(uint rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
}
