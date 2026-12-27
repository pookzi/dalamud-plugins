using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PookziMeter;

/// <summary>Finds the fonts and bar textures that the addons in a World of Warcraft folder bring along. Only reads.</summary>
internal static class WowFolder
{
    internal sealed record Item(string Name, string Addon, string Path);
    internal sealed record Found(List<Item> Fonts, List<Item> Bars);

    private const long MaxFont = 32 * 1024 * 1024;

    /// <summary>Where World of Warcraft is installed, or an empty text.</summary>
    public static string Guess()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft");
            if (key?.GetValue("InstallPath") is string path && Directory.Exists(path))
            {
                path = Path.TrimEndingDirectorySeparator(path);
                // The entry points at one edition of the game, such as _retail_.
                return Path.GetFileName(path).StartsWith('_') ? Path.GetDirectoryName(path)! : path;
            }
        }
        catch (Exception ex) { Svc.Log.Debug(ex, "no World of Warcraft entry"); }
        foreach (var drive in Environment.GetLogicalDrives())
        foreach (var inside in new[] { "", "Program Files (x86)", "Games" })
        {
            var path = Path.Combine(drive, inside, "World of Warcraft");
            if (Directory.Exists(path)) return path;
        }
        return "";
    }

    /// <summary>The folder may be the game's, one edition's, or an AddOns folder itself. Takes a while: not for the game's own thread.</summary>
    public static Found Search(string folder)
    {
        var fonts = new List<Item>();
        var bars = new List<Item>();
        var seen = new HashSet<(string, long)>();
        foreach (var addons in AddonFolders(folder))
        foreach (var path in Directory.EnumerateFiles(addons, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 10 }))
        {
            try
            {
                var kind = WowPictures.Kind(path);
                var font = kind is ".ttf" or ".otf";
                if (!font && kind is not (".tga" or ".blp" or ".png")) continue;
                if (font ? !IsFont(path) : !LooksLikeBar(path)) continue;
                // Many addons bring the same file.
                if (!seen.Add((Path.GetFileName(path).ToLowerInvariant(), new FileInfo(path).Length))) continue;
                var addon = Path.GetRelativePath(addons, path).Split(Path.DirectorySeparatorChar)[0];
                (font ? fonts : bars).Add(new Item(Path.GetFileNameWithoutExtension(path), addon, path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* skip this file */ }
        }
        return new Found(Sorted(fonts), Sorted(bars));
    }

    private static List<Item> Sorted(List<Item> items) =>
        items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Addon, StringComparer.OrdinalIgnoreCase).ToList();

    private static List<string> AddonFolders(string folder)
    {
        var found = new List<string>();
        if (!Directory.Exists(folder)) return found;
        folder = Path.TrimEndingDirectorySeparator(folder);
        if (Path.GetFileName(folder).Equals("AddOns", StringComparison.OrdinalIgnoreCase)) return [folder];
        foreach (var edition in Directory.EnumerateDirectories(folder, "_*_").Prepend(folder))
        {
            var addons = Path.Combine(edition, "Interface", "AddOns");
            if (Directory.Exists(addons)) found.Add(addons);
        }
        return found;
    }

    /// <summary>Bar textures are wide and low, and their file or folder says what they are.</summary>
    private static bool LooksLikeBar(string path)
    {
        var name = Path.GetFileName(path);
        var folder = Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
        if (!Has(folder, "bar") && !Has(folder, "textur") && !Has(name, "bar")) return false;
        if (Has(name, "border") || Has(name, "spark") || Has(name, "glow")) return false;
        if (WowPictures.Size(path) is not var (width, height) || width > 1024 || height > 256) return false;
        // A folder made for bar textures can hold plain squares too.
        return Has(folder, "statusbar") || Has(folder, "bartextur") || width >= 32 && width >= height * 3;
    }

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    /// <summary>A quick look at the list of parts inside, so that a broken file never reaches the game's font reader.</summary>
    public static bool IsFont(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (file.Length is < 1000 or > MaxFont) return false;
        Span<byte> d = stackalloc byte[12 + 16 * 64];
        var read = file.ReadAtLeast(d, d.Length, false);
        // 0x00010000 or "true": outlines in the TrueType way. "OTTO": in the PostScript way.
        var kind = BinaryPrimitives.ReadUInt32BigEndian(d);
        if (kind is not (0x00010000 or 0x74727565 or 0x4F54544F)) return false;
        int parts = BinaryPrimitives.ReadUInt16BigEndian(d[4..]);
        if (parts > 64 || read < 12 + parts * 16) return false;
        int needed = 0;
        for (var i = 0; i < parts; i++)
        {
            var part = d.Slice(12 + i * 16, 16);
            if (BinaryPrimitives.ReadUInt32BigEndian(part[8..]) + (long)BinaryPrimitives.ReadUInt32BigEndian(part[12..]) > file.Length) return false;
            if (part.StartsWith("cmap"u8) || part.StartsWith("head"u8) || part.StartsWith("hhea"u8) || part.StartsWith("hmtx"u8) ||
                part.StartsWith("glyf"u8) || part.StartsWith("CFF "u8)) needed++;
        }
        return needed >= 5;
    }
}
