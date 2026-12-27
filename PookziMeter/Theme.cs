using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace PookziMeter;

/// <summary>The look: shaded bars, dark backgrounds, black shadow borders, outlined text and job colors.</summary>
internal static class Theme
{
    // Slight zoom on icons, so their beveled edge is cut off.
    private static readonly Vector2 UvMin = new(0.07f, 0.07f);
    private static readonly Vector2 UvMax = new(0.93f, 0.93f);

    private static IDalamudTextureWrap? bar;

    /// <summary>The picture for the bars; null for our own. The old one is thrown away, so not while a frame is being drawn.</summary>
    public static void SetBar(IDalamudTextureWrap? picture)
    {
        bar?.Dispose();
        bar = picture;
    }

    /// <summary>From the settings.</summary>
    public static float UserScale = 1f;
    public static bool JobColors = true;

    /// <summary>Screen pixels per unit; the screen is always 1080 units high.</summary>
    public static float Scale => MathF.Max(0.1f, ImGui.GetMainViewport().Size.Y / 1080f * UserScale);
    public static float Px(float units) => units * Scale;

    public static readonly Vector4 White = new(1f, 1f, 1f, 1f);
    public static readonly Vector4 MeterBg = new(0.176f, 0.176f, 0.176f, 1f);
    private static readonly Vector4 OneColor = new(0.145f, 0.757f, 0.114f, 1f);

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

    /// <summary>Status bar with the shaded look, background and border. frac 0..1, fills from the left.</summary>
    public static void Bar(ImDrawListPtr dl, Vector2 min, Vector2 max, float frac, Vector4 fill, Vector4 bg, bool border = true, float alpha = 1f)
    {
        dl.AddRectFilled(min, max, Col(bg, alpha));
        Fill(dl, min, max, 0f, float.IsFinite(frac) ? frac : 0f, fill, alpha);
        if (border) Border(dl, min, max, alpha);
    }

    /// <summary>Only the textured fill between two fractions.</summary>
    public static void Fill(ImDrawListPtr dl, Vector2 min, Vector2 max, float from, float to, Vector4 fill, float alpha = 1f)
    {
        from = Math.Clamp(from, 0f, 1f);
        to = Math.Clamp(to, 0f, 1f);
        if (to <= from) return;
        var w = max.X - min.X;
        var a = new Vector2(min.X + w * from, min.Y);
        var b = new Vector2(min.X + w * to, max.Y);
        bar ??= Svc.Textures.CreateFromRaw(RawImageSpecification.Rgba32(BarPicture.Width, BarPicture.Height), BarPicture.Paint(), "meter bar");
        dl.AddImage(bar.Handle, a, b, new Vector2(from, 0), new Vector2(to, 1), Col(fill, alpha));
    }

    /// <summary>1234567 -> "1.23M".</summary>
    public static string Short(double v) => v switch
    {
        >= 1e9 => (v / 1e9).ToString("0.00") + "B",
        >= 1e6 => (v / 1e6).ToString("0.00") + "M",
        >= 1e3 => (v / 1e3).ToString("0.0") + "K",
        _ => v.ToString("0"),
    };

    /// <summary>A color for each job (row id of ClassJob).</summary>
    public static Vector4 JobColor(uint job) => !JobColors ? OneColor : job switch
    {
        1 or 19 => Hex(0xF48CBA),            // PLD
        3 or 21 => Hex(0xC69B6D),            // WAR
        32 => Hex(0xC41E3A),                 // DRK
        37 => Hex(0xB08D57),                 // GNB
        6 or 24 => Hex(0xFFFFFF),            // WHM
        28 => Hex(0x8788EE),                 // SCH
        33 => Hex(0xF5D98B),                 // AST
        40 => Hex(0x33937F),                 // SGE
        2 or 20 => Hex(0x00FF98),            // MNK
        4 or 22 => Hex(0x0070DD),            // DRG
        29 or 30 => Hex(0xFFF468),           // NIN
        34 => Hex(0xFF7C0A),                 // SAM
        39 => Hex(0xA330C9),                 // RPR
        41 => Hex(0x5FD35F),                 // VPR
        5 or 23 => Hex(0xAAD372),            // BRD
        31 => Hex(0x6EE1D6),                 // MCH
        38 => Hex(0xE8A0D8),                 // DNC
        7 or 25 => Hex(0x3FC7EB),            // BLM
        26 or 27 => Hex(0x2D9B78),           // SMN
        35 => Hex(0xE8536B),                 // RDM
        36 => Hex(0x4C9BE8),                 // BLU
        42 => Hex(0xFC92E1),                 // PCT
        _ => Hex(0xB8A98A),
    };

    public static Vector4 Hex(uint rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
}
