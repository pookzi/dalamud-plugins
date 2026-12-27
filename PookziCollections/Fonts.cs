using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;

namespace PookziCollections;

/// <summary>The window's font in every size that is on screen. Letters drawn at another size than they were made in come out blurry.</summary>
internal static class Fonts
{
    private static readonly ushort[] Letters =
        { 0x20, 0x17F, 0x218, 0x219, 0x2013, 0x2014, 0x2018, 0x201E, 0x2020, 0x2022, 0x2026, 0x2026, 0x20AC, 0x20AC, 0x2122, 0x2122, 0x2212, 0x2212, 0 };
    private const int Most = 12;

    private static readonly Dictionary<int, IFontHandle> sizes = new();
    private static IFontAtlas? atlas;
    private static string file = "";

    public static void Load()
    {
        file = Path.Combine(Path.GetDirectoryName(Svc.PluginInterface.AssemblyLocation.FullName)!, "Media", "Overpass-Bold.ttf");
        if (File.Exists(file)) atlas = Svc.PluginInterface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, false, "pookzi collections");
    }

    public static void Unload()
    {
        foreach (var font in sizes.Values) font.Dispose();
        sizes.Clear();
        atlas?.Dispose();
        atlas = null;
    }

    /// <summary>The font for this size; null, with nothing to undo, while it loads.</summary>
    public static IDisposable? Push(float px)
    {
        if (atlas == null) return null;
        var size = (int)MathF.Round(px);
        if (!sizes.TryGetValue(size, out var font))
        {
            // Only after somebody played with the size slider.
            if (sizes.Count >= Most)
            {
                foreach (var old in sizes.Values.ToList()) old.Dispose();
                sizes.Clear();
            }
            sizes[size] = font = atlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
            {
                var main = tk.AddFontFromFile(file, new SafeFontConfig { SizePx = size, GlyphRanges = Letters, OversampleH = 1, OversampleV = 1, PixelSnapH = true });
                // Names of other languages and the game's own symbols.
                tk.AddGameGlyphs(new GameFontStyle(GameFontFamily.Axis, size), new ushort[] { 0xE020, 0xE0DB, 0 }, main);
                tk.Font = main;
            }));
        }
        return font.Available ? font.Push() : null;
    }
}
