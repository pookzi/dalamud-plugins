using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>Draws the window in units of its own, so that it looks the same at every size.</summary>
public sealed class Canvas
{
    public static readonly Vector4 Gold = new(1f, 0.82f, 0f, 1f);
    public static readonly Vector4 White = new(0.96f, 0.94f, 0.9f, 1f);
    public static readonly Vector4 Soft = new(0.72f, 0.68f, 0.6f, 1f);
    public static readonly Vector4 Dim = new(0.5f, 0.48f, 0.44f, 1f);
    public static readonly Vector4 Green = new(0.35f, 0.9f, 0.35f, 1f);
    public static readonly Vector4 Bronze = new(0.5f, 0.38f, 0.2f, 1f);
    public static readonly Vector4 BronzeLight = new(0.78f, 0.62f, 0.36f, 1f);
    private static readonly Vector4 Black = new(0f, 0f, 0f, 1f);

    private ImDrawListPtr dl;
    private Vector2 origin;
    public float Scale { get; private set; } = 1f;

    public void Begin(Vector2 at, float scale)
    {
        dl = ImGui.GetWindowDrawList();
        origin = at;
        Scale = scale;
    }

    private Vector2 At(float x, float y) => new(MathF.Round(origin.X + x * Scale), MathF.Round(origin.Y + y * Scale));
    private static uint C(Vector4 c) => ImGui.ColorConvertFloat4ToU32(c);

    // ---- Shapes ----

    public void Fill(float x, float y, float w, float h, Vector4 color, float round = 0f) => dl.AddRectFilled(At(x, y), At(x + w, y + h), C(color), round * Scale);

    public void Shade(float x, float y, float w, float h, Vector4 top, Vector4 bottom) =>
        dl.AddRectFilledMultiColor(At(x, y), At(x + w, y + h), C(top), C(top), C(bottom), C(bottom));

    public void Outline(float x, float y, float w, float h, Vector4 color, float round = 0f, float thick = 1f) =>
        dl.AddRect(At(x, y), At(x + w, y + h), C(color), round * Scale, ImDrawFlags.None, MathF.Max(1f, MathF.Round(thick * Scale)));

    public void Line(float x1, float y1, float x2, float y2, Vector4 color, float thick = 1f) => dl.AddLine(At(x1, y1), At(x2, y2), C(color), thick * Scale);

    /// <summary>A sunken box with a thin metal edge.</summary>
    public void Inset(float x, float y, float w, float h)
    {
        Shade(x, y, w, h, new(0.035f, 0.03f, 0.028f, 1f), new(0.075f, 0.065f, 0.055f, 1f));
        Outline(x, y, w, h, Black, 0f, 2f);
        Outline(x - 1, y - 1, w + 2, h + 2, Bronze with { W = 0.65f });
    }

    public void Clip(float x, float y, float w, float h) => dl.PushClipRect(At(x, y), At(x + w, y + h), true);
    public void Unclip() => dl.PopClipRect();

    // ---- Pictures ----

    public void Icon(uint icon, float x, float y, float size, bool bright = true, Vector4? edge = null)
    {
        Gfx.Icon(dl, icon, At(x, y), At(x + size, y + size), C(bright ? new(1f, 1f, 1f, 1f) : new(0.36f, 0.36f, 0.38f, 1f)));
        Outline(x, y, size, size, Black, 0f, 1f);
        if (edge is { } e) Outline(x - 1, y - 1, size + 2, size + 2, e, 1f, 1.5f);
    }

    /// <summary>A picture in the middle of a box, as large as fits; false when the game has none with this number.</summary>
    public bool Picture(uint icon, float x, float y, float w, float h, bool bright)
    {
        var tex = Gfx.GameIcon(icon);
        if (tex == null || tex.Width <= 1) return false;
        var fit = MathF.Min(w / tex.Width, h / tex.Height);
        var (pw, ph) = (tex.Width * fit, tex.Height * fit);
        var (px, py) = (x + (w - pw) / 2, y + (h - ph) / 2);
        dl.AddImage(tex.Handle, At(px, py), At(px + pw, py + ph), Vector2.Zero, Vector2.One, C(bright ? new(1f, 1f, 1f, 1f) : new(0.5f, 0.5f, 0.52f, 1f)));
        return true;
    }

    public void Check(float x, float y, float size)
    {
        var points = new[] { new Vector2(x, y + size * 0.55f), new Vector2(x + size * 0.38f, y + size * 0.9f), new Vector2(x + size, y + size * 0.1f) };
        foreach (var (color, thick) in new[] { (Black, 5f), (Green, 2.6f) })
        {
            Line(points[0].X, points[0].Y, points[1].X, points[1].Y, color, thick);
            Line(points[1].X, points[1].Y, points[2].X, points[2].Y, color, thick);
        }
    }

    public void Star(float x, float y, float size, bool filled)
    {
        var center = At(x + size / 2, y + size / 2);
        var points = new Vector2[10];
        for (var i = 0; i < 10; i++)
        {
            var angle = MathF.PI * i / 5f - MathF.PI / 2f;
            points[i] = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * size * Scale * (i % 2 == 0 ? 0.5f : 0.22f);
        }
        for (var i = 0; i < 10; i++)
        {
            if (filled) dl.AddTriangleFilled(center, points[i], points[(i + 1) % 10], C(Gold));
            else dl.AddLine(points[i], points[(i + 1) % 10], C(Dim), Scale * 1.2f);
        }
    }

    // ---- Words ----

    public float Width(string text, float size)
    {
        using var font = Fonts.Push(size * Scale);
        return Gfx.TextSize(text, size * Scale).X / Scale;
    }

    public void Text(string text, float x, float y, float size, Vector4 color, float max = 0f)
    {
        using var font = Fonts.Push(size * Scale);
        if (max > 0) text = Cut(text, size * Scale, max * Scale);
        var at = At(x, y);
        dl.AddText(ImGui.GetFont(), size * Scale, at + Vector2.One, C(Black with { W = 0.85f * color.W }), text);
        dl.AddText(ImGui.GetFont(), size * Scale, at, C(color), text);
    }

    public void Centered(string text, float x, float y, float size, Vector4 color, float max = 0f)
    {
        var width = Width(text, size);
        if (max > 0) width = MathF.Min(width, max);
        Text(text, x - width / 2, y, size, color, max);
    }

    private static string Cut(string text, float px, float max)
    {
        if (Gfx.TextSize(text, px).X <= max) return text;
        var (low, high) = (0, text.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Gfx.TextSize(text[..middle] + "…", px).X <= max) low = middle;
            else high = middle - 1;
        }
        return text[..low].TrimEnd() + "…";
    }

    private readonly Dictionary<(string, float, float, float), List<string>> wrapped = new();

    private List<string> Wrap(string text, float size, float max)
    {
        var key = (text, size, max, Scale);
        if (wrapped.TryGetValue(key, out var lines)) return lines;
        using var font = Fonts.Push(size * Scale);
        lines = new List<string>();
        foreach (var part in text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = "";
            foreach (var word in part.Split(' '))
            {
                var longer = line.Length == 0 ? word : $"{line} {word}";
                if (line.Length > 0 && Gfx.TextSize(longer, size * Scale).X > max * Scale)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = longer;
            }
            if (line.Length > 0) lines.Add(line);
        }
        // Not kept while the font still loads: the width is another one then.
        if (font == null) return lines;
        if (wrapped.Count > 600) wrapped.Clear();
        return wrapped[key] = lines;
    }

    /// <summary>Text over several lines. Returns how tall it is.</summary>
    public float Paragraph(string text, float x, float y, float size, Vector4 color, float max, int most = 99)
    {
        var lines = Wrap(text, size, max);
        var shown = Math.Min(lines.Count, most);
        for (var i = 0; i < shown; i++) Text(i == most - 1 && lines.Count > most ? lines[i] + " …" : lines[i], x, y + i * size * 1.25f, size, color, max);
        return shown * size * 1.25f;
    }

    // ---- Things to click ----

    /// <summary>Left click on a part of the window. <paramref name="hovered"/> is true while the mouse is on it.</summary>
    public bool Click(string id, float x, float y, float w, float h, out bool hovered)
    {
        ImGui.SetCursorScreenPos(At(x, y));
        var clicked = ImGui.InvisibleButton(id, Vector2.Max(new Vector2(w, h) * Scale, Vector2.One));
        hovered = ImGui.IsItemHovered();
        return clicked;
    }

    public bool Hover(float x, float y, float w, float h)
    {
        var mouse = ImGui.GetIO().MousePos;
        var (a, b) = (At(x, y), At(x + w, y + h));
        return ImGui.IsWindowHovered() && mouse.X >= a.X && mouse.X < b.X && mouse.Y >= a.Y && mouse.Y < b.Y;
    }

    /// <summary>The red metal button.</summary>
    public bool Button(string text, float x, float y, float w, float h, bool enabled = true, string tip = "")
    {
        var clicked = Click($"##button {text} {x}", x, y, w, h, out var over) && enabled;
        var light = !enabled ? 0.35f : over ? 1.35f : 1f;
        if (enabled) Shade(x, y, w, h, new Vector4(0.5f, 0.07f, 0.05f, 1f) * new Vector4(light, light, light, 1f), new Vector4(0.24f, 0.03f, 0.02f, 1f) * new Vector4(light, light, light, 1f));
        else Shade(x, y, w, h, new(0.2f, 0.19f, 0.18f, 1f), new(0.11f, 0.1f, 0.1f, 1f));
        Outline(x, y, w, h, Black, 2f, 2f);
        Outline(x - 1, y - 1, w + 2, h + 2, enabled ? BronzeLight : Bronze, 3f);
        Centered(text, x + w / 2, y + h / 2 - 8, 14, enabled ? over ? White : Gold : Dim, w - 8);
        if (over && tip.Length > 0) ImGui.SetTooltip(tip);
        return clicked;
    }

    public void Progress(string label, int have, int all, float x, float y, float w, float h)
    {
        Inset(x, y, w, h);
        var part = all > 0 ? (float)have / all : 0f;
        if (part > 0) Shade(x + 1, y + 1, (w - 2) * part, h - 2, new(0.1f, 0.62f, 0.16f, 1f), new(0.03f, 0.32f, 0.07f, 1f));
        Text(label, x + 8, y + h / 2 - 7.5f, 13, White, w * 0.6f);
        var count = $"{have:N0} / {all:N0}";
        Text(count, x + w - 8 - Width(count, 13), y + h / 2 - 7.5f, 13, White);
    }

    public bool Search(string id, ref string text, float x, float y, float w, float h, string hint = "Search")
    {
        Inset(x, y, w, h);
        ImGui.SetCursorScreenPos(At(x + 4, y + 1));
        ImGui.SetNextItemWidth((w - 8) * Scale);
        using var font = Fonts.Push(14 * Scale);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, 0u);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4 * Scale, MathF.Max(0f, (h - 2) * Scale - ImGui.GetFontSize()) / 2f));
        var changed = ImGui.InputTextWithHint(id, hint, ref text, 80);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        return changed;
    }

    /// <summary>Mouse wheel and bar of a list. Returns the new place.</summary>
    public float Scroll(string id, float place, float content, float x, float y, float w, float h, float step)
    {
        var most = MathF.Max(0f, content - h);
        var wheel = ImGui.GetIO().MouseWheel;
        if (wheel != 0 && Hover(x, y, w, h)) place -= wheel * step;
        if (most <= 0) return 0f;
        var (bx, bh) = (x + w - 9, MathF.Max(24f, h * h / content));
        Fill(bx, y + 2, 7, h - 4, new(0f, 0f, 0f, 0.55f), 3f);
        ImGui.SetCursorScreenPos(At(bx - 2, y));
        ImGui.InvisibleButton(id, new Vector2(11, h) * Scale);
        if (ImGui.IsItemActive()) place = (((ImGui.GetIO().MousePos.Y - origin.Y) / Scale) - y - bh / 2) / (h - bh) * most;
        place = Math.Clamp(place, 0f, most);
        Fill(bx, y + 2 + (h - 4 - bh) * place / most, 7, bh, ImGui.IsItemActive() || ImGui.IsItemHovered() ? BronzeLight : Bronze, 3f);
        return place;
    }
}
