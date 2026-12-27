using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;

namespace PookziMeter;

/// <summary>The meter's font in every size that is on screen: Overpass Bold, or one the user picked.</summary>
internal static class Fonts
{
    private static IFontHandle? small, big;

    // What the font is asked for (Latin, common punctuation). Without this only Latin-1 is loaded and ’ or … become "?".
    private static readonly ushort[] FontRanges =
        { 0x20, 0x17F, 0x218, 0x219, 0x2013, 0x2014, 0x2018, 0x201E, 0x2020, 0x2022, 0x2026, 0x2026, 0x20AC, 0x20AC, 0x2122, 0x2122, 0x2212, 0x2212, 0 };
    // Everything else (Japanese, game symbols) comes from the game's own font. Must not overlap the list above.
    private static readonly ushort[] GameRanges = { 0x2015, 0x2017, 0x2025, 0x2025, 0x2027, 0x20AB, 0x20AD, 0x2121, 0x2123, 0x2211, 0x2213, 0xFFEE, 0 };

    private static string BuiltIn => Path.Combine(Path.GetDirectoryName(Svc.PluginInterface.AssemblyLocation.FullName)!, "Media", "Overpass-Bold.ttf");

    /// <summary>What went wrong with the font, if anything.</summary>
    public static string? Problem => small?.LoadException?.Message ?? big?.LoadException?.Message;

    /// <summary>Loads a font file; null for our own. The old fonts are thrown away, so not while a frame is being drawn.</summary>
    public static void Load(string? file)
    {
        Unload();
        var font = file ?? BuiltIn;
        if (!File.Exists(font)) return;
        // In atlases of our own, so that a font that doesn't work can't take other plugins' fonts with it.
        var atlas = baseAtlas = Svc.PluginInterface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, false, "meter");
        sharpAtlas = Svc.PluginInterface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, false, "meter sharp");
        IFontHandle Make(float px) => atlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
        {
            var main = tk.AddFontFromFile(font, new SafeFontConfig { SizePx = px, GlyphRanges = FontRanges });
            tk.AddGameGlyphs(new GameFontStyle(GameFontFamily.Axis, px), GameRanges, main);
            tk.Font = main;
        }));
        small = Make(20f);
        big = Make(40f);
        fontPath = font;
    }

    public static void Unload()
    {
        small?.Dispose();
        big?.Dispose();
        small = big = null;
        foreach (var s in sharp.Values) s.Handle?.Dispose();
        sharp.Clear();
        baseAtlas?.Dispose();
        sharpAtlas?.Dispose();
        baseAtlas = sharpAtlas = null;
        fontPath = null;
    }

    /// <summary>The best font there is for this text at this size; null, with nothing to undo, while they load.</summary>
    public static IDisposable? Push(float px, string text) => PushSharp(px, text) ?? PushFont(px);

    // Letters drawn at another size than they were made in come out blurry, so every text size in use gets its own
    // font, made for exactly that many pixels. They hold no Japanese (too large); such text keeps the two fonts above.
    private sealed class Sharp { public IFontHandle? Handle; public long First, Last; }
    private const int MaxSharp = 24;
    private static readonly ushort[] SymbolRanges = { 0xE020, 0xE0DB, 0 };
    private static readonly Dictionary<int, Sharp> sharp = new();
    private static IFontAtlas? baseAtlas, sharpAtlas;
    private static string? fontPath;

    /// <summary>True when the sharp fonts have every character of the text.</summary>
    private static bool Covers(string text)
    {
        foreach (var c in text)
        {
            var found = false;
            for (var i = 0; !found && FontRanges[i] != 0; i += 2) found = c >= FontRanges[i] && c <= FontRanges[i + 1];
            if (!found && c is < '\uE020' or > '\uE0DB') return false;
        }
        return true;
    }

    /// <summary>The font made for this size (whole pixels); null, with nothing to undo, while there is none for this text.</summary>
    private static IDisposable? PushSharp(float px, string text)
    {
        if (sharpAtlas == null || fontPath == null || px is < 6f or > 60f || !Covers(text)) return null;
        var size = (int)MathF.Round(px);
        var now = Environment.TickCount64;
        if (!sharp.TryGetValue(size, out var s)) sharp[size] = s = new Sharp { First = now };
        else if (now - s.Last > 2000 && s.Handle == null) s.First = now;
        s.Last = now;
        if (s.Handle == null)
        {
            // Wait a moment, so dragging a size slider doesn't make a font for every step.
            if (now - s.First < 400) return null;
            if (sharp.Values.Count(x => x.Handle != null) >= MaxSharp)
            {
                var old = sharp.Where(x => x.Value.Handle != null).MinBy(x => x.Value.Last);
                if (now - old.Value.Last < 30000) return null;
                old.Value.Handle!.Dispose();
                sharp.Remove(old.Key);
            }
            var font = fontPath;
            s.Handle = sharpAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
            {
                var main = tk.AddFontFromFile(font, new SafeFontConfig { SizePx = size, GlyphRanges = FontRanges, OversampleH = 1, OversampleV = 1, PixelSnapH = true });
                tk.AddGameGlyphs(new GameFontStyle(GameFontFamily.Axis, size), SymbolRanges, main);
                tk.Font = main;
            }));
        }
        return s.Handle.Available ? s.Handle.Push() : null;
    }

    private static IDisposable? PushFont(float px)
    {
        var h = px > 26f ? big : small;
        return h is { Available: true } ? h.Push() : null;
    }
}
