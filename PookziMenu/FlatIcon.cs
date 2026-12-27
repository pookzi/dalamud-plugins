using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Data.Files;

namespace PookziMenu;

/// <summary>One of the game's gold symbols as a plain white shape, painted at an exact size in pixels.</summary>
internal static class FlatIcon
{
    // The gold runs from white to brown; darker than that is the shadow around it.
    private const float Shadow = 0.22f, Gold = 0.45f;
    private const int Samples = 6;

    // Null: the game has no such symbol.
    private static readonly Dictionary<(uint Icon, int Size), IDalamudTextureWrap?> made = new();

    /// <summary>False when there is no such symbol. size is the longest side of the shape, in pixels.</summary>
    public static bool Draw(ImDrawListPtr dl, uint icon, Vector2 centre, int size, uint color)
    {
        if (!made.TryGetValue((icon, size), out var picture))
        {
            if (made.Count >= 16) Drop();
            // A symbol that can't be read must not take the menu down; the button then keeps its own symbol.
            try { picture = Load(icon, size); }
            catch (Exception ex) { Svc.Log.Warning(ex, $"symbol {icon} can't be read"); }
            made[(icon, size)] = picture;
        }
        if (picture == null) return false;
        // Whole pixels, or the picture gets blurry.
        var a = centre - picture.Size * 0.5f;
        a = new Vector2(MathF.Round(a.X), MathF.Round(a.Y));
        dl.AddImage(picture.Handle, a, a + picture.Size, Vector2.Zero, Vector2.One, color);
        return true;
    }

    public static void Drop()
    {
        foreach (var picture in made.Values) picture?.Dispose();
        made.Clear();
    }

    private static IDalamudTextureWrap? Load(uint icon, int size)
    {
        if (size < 1 || !Svc.Textures.TryGetIconPath(new GameIconLookup(icon), out var path)) return null;
        var file = Svc.Data.GetFile<TexFile>(path);
        if (file == null) return null;
        int w = file.Header.Width, h = file.Header.Height;
        if (file.ImageData.Length < w * h * 4) return null;
        var pixels = Paint(file.ImageData, w, h, size);
        return pixels == null ? null : Svc.Textures.CreateFromRaw(RawImageSpecification.Rgba32(size, size), pixels, "menu symbol");
    }

    /// <summary>size x size pixels, RGBA, with the shape in the middle. Null when the picture (BGRA) holds no shape.</summary>
    internal static byte[]? Paint(byte[] bgra, int w, int h, int size)
    {
        var shape = new float[w * h];
        int left = w, top = h, right = -1, bottom = -1;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            var light = Math.Max(bgra[i], Math.Max(bgra[i + 1], bgra[i + 2])) / 255f;
            var solid = Math.Clamp((light - Shadow) / (Gold - Shadow), 0f, 1f) * bgra[i + 3] / 255f;
            shape[y * w + x] = solid;
            if (solid < 0.3f) continue;
            (left, right) = (Math.Min(left, x), Math.Max(right, x));
            (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
        }
        if (right < 0) return null;

        var step = Math.Max(right - left + 1, bottom - top + 1) / (float)size;
        var from = new Vector2(left + right + 1, top + bottom + 1) * 0.5f - new Vector2(size * step * 0.5f);
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var sum = 0f;
            for (var s = 0; s < Samples * Samples; s++)
                sum += At(shape, w, h, from + new Vector2(x + (s % Samples + 0.5f) / Samples, y + (s / Samples + 0.5f) / Samples) * step);
            var i = (y * size + x) * 4;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
            pixels[i + 3] = (byte)MathF.Round(255f * sum / (Samples * Samples));
        }
        return pixels;
    }

    /// <summary>The shape between its pixels.</summary>
    private static float At(float[] shape, int w, int h, Vector2 p)
    {
        float x = p.X - 0.5f, y = p.Y - 0.5f;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        return (Pixel(x0, y0) * (1f - fx) + Pixel(x0 + 1, y0) * fx) * (1f - fy) + (Pixel(x0, y0 + 1) * (1f - fx) + Pixel(x0 + 1, y0 + 1) * fx) * fy;

        float Pixel(int px, int py) => px < 0 || py < 0 || px >= w || py >= h ? 0f : shape[py * w + px];
    }
}
