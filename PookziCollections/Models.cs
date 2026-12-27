using System.Collections.Generic;

namespace PookziCollections;

/// <summary>Where something comes from, in groups that can be filtered.</summary>
public enum SourceKind
{
    Dungeon, Trial, Raid, Duty, Monster, Fate, Treasure, Shop, Crafted, Quest, Achievement, PvP, GoldSaucer, Venture, Event, OnlineStore, Other, Gone,
}

/// <summary>One way to get something: "Dungeon", "Sastasha", "Denn the Orcatoothed".</summary>
public sealed record Source(SourceKind Kind, string Label, string Text, string Detail = "");

/// <summary>A mount, a minion or an emote.</summary>
public sealed class Creature
{
    public uint Id;
    public string Name = "";
    public uint Icon, Picture;
    public string About = "", Quote = "", Patch = "";
    public int Order;
    public int Seats = 1;
    /// <summary>What to type for it, for emotes.</summary>
    public string Command = "";
    public List<Source> Sources = new();
}

/// <summary>One piece of gear, with every way to get it.</summary>
public sealed class Piece
{
    public uint Id;
    public string Name = "";
    public ushort Icon;
    public uint ItemLevel;
    public byte EquipLevel;
    public byte Rarity;
    public byte Dyes;
    public uint Jobs;
    public string Patch = "";
    /// <summary>Row in the armoire's list, or -1 when it can't be stored there.</summary>
    public int Armoire = -1;
    public List<Source> Sources = new();
    /// <summary>Everything that can be searched, in small letters.</summary>
    public string Words = "";
}

public enum GearSlot { Head, Body, Hands, Legs, Feet, Ears, Neck, Wrists, Ring, Weapon, OffHand }

/// <summary>An appearance: all pieces that look the same.</summary>
public sealed class Look
{
    public GearSlot Slot;
    /// <summary>The kind of weapon (row of ItemUICategory).</summary>
    public uint Category;
    public List<Piece> Pieces = new();
}

/// <summary>One of the game's outfits, with its pieces by place (0 to 10).</summary>
public sealed class Outfit
{
    public uint Id;
    public string Name = "";
    public ushort Icon;
    public List<(int Place, Piece Piece)> Pieces = new();
}

/// <summary>Everything there is to collect.</summary>
public sealed class Catalog
{
    public List<Creature> Mounts = new(), Minions = new(), Emotes = new();
    public Dictionary<GearSlot, List<Look>> Looks = new();
    public List<Outfit> Outfits = new();
    public Dictionary<uint, Piece> Pieces = new();
    /// <summary>Kinds of weapons, with their names; the ones for fighting first, then the tools.</summary>
    public List<(uint Id, string Name)> Weapons = new();
    public Dictionary<uint, uint> WeaponIcons = new();
    public Dictionary<GearSlot, uint> SlotIcons = new();
    public Dictionary<uint, Outfit> OutfitsById = new();
    public Dictionary<uint, Dye> Dyes = new();
    /// <summary>The dyes in the order of the game's own list.</summary>
    public List<Dye> DyeList = new();
    /// <summary>Pieces that fit in the armoire.</summary>
    public List<Piece> InArmoire = new();
}
