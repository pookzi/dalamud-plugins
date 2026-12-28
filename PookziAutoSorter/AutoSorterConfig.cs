using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace PookziAutoSorter.AutoSorter;

/// <summary>Where one kind of mod goes, and the color of that folder.</summary>
[Serializable]
public class KindFolder
{
    public SortKind Kind;
    /// <summary>Can be inside another one, such as Clothes/Hats. Empty means that these mods stay where they are.</summary>
    public string Folder = string.Empty;
    public Vector3 Color;
}

/// <summary>A color that somebody picked for one of their own folders.</summary>
[Serializable]
public class FolderColor
{
    /// <summary>The whole way to it, such as Outfits/Bikinis.</summary>
    public string Folder = string.Empty;
    public Vector3 Color;
}

/// <summary>A mod that was moved, so that it can be put back.</summary>
[Serializable]
public class MovedMod
{
    /// <summary>The mod's folder name on the disk.</summary>
    public string Mod = string.Empty;
    public string From = string.Empty;
    public string To = string.Empty;
}

[Serializable]
public class AutoSorterConfig
{
    public bool SortNewMods = true;
    public bool TellInChat = true;
    public bool ColorFolders = true;
    /// <summary>Leaves mods alone that somebody already put into a folder.</summary>
    public bool OnlyLooseMods;
    /// <summary>All folders go inside this one. Empty means that they are at the top of the list.</summary>
    public string MainFolder = string.Empty;
    /// <summary>Folders that are never sorted, with commas in between.</summary>
    public string LeaveAlone = string.Empty;
    public List<KindFolder> Folders = new();
    /// <summary>For folders that aren't in the list above, such as the ones inside them.</summary>
    public List<FolderColor> OwnColors = new();
    /// <summary>The mods that were sorted last, as they were imported. The newest first.</summary>
    public List<MovedMod> Recent = new();
    /// <summary>What was moved the last time the whole list was sorted.</summary>
    public List<MovedMod> LastBatch = new();

    /// <summary>Fills in the kinds that aren't in the list yet. Returns true when it changed something.</summary>
    public bool AddMissingFolders()
    {
        var missing = StartFolders().Where(s => !Folders.Exists(f => f.Kind == s.Kind)).ToList();
        Folders.AddRange(missing);
        return missing.Count > 0;
    }

    public static List<KindFolder> StartFolders() =>
    [
        New(SortKind.Hair, "Hair", 0x5AA9FF),
        New(SortKind.Face, "Face and Makeup", 0xFF8FC7),
        New(SortKind.Body, "Body and Skin", 0xFFB37A),
        New(SortKind.Outfit, "Outfits", 0x62D26F),
        New(SortKind.Accessory, "Accessories", 0x4FD6C4),
        New(SortKind.Weapon, "Weapons", 0xA9B8C9),
        New(SortKind.Animation, "Animations", 0xFF5C5C),
        New(SortKind.Ability, "Job Skills", 0xB98CFF),
        New(SortKind.Creature, "Minions and Mounts", 0xFFDD57),
        New(SortKind.World, "Housing and World", 0xC79A6B),
        New(SortKind.Interface, "Interface", 0xE3E3E3),
        New(SortKind.Sound, "Music and Sounds", 0xE86BE8),
    ];

    private static KindFolder New(SortKind kind, string folder, int color) =>
        new() { Kind = kind, Folder = folder, Color = new Vector3(color >> 16, (color >> 8) & 255, color & 255) / 255f };
}
