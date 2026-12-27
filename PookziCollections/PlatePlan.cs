using System;
using System.Linq;

namespace PookziCollections;

/// <summary>A glamour plate made in this window, to be put into one of the game's plates at the glamour dresser.</summary>
public sealed class PlatePlan
{
    public const int Places = 12;

    /// <summary>In the order of the game's own plates.</summary>
    public static readonly (GearSlot Slot, string Name)[] Slots =
    {
        (GearSlot.Weapon, "Weapon"), (GearSlot.OffHand, "Off hand"), (GearSlot.Head, "Head"), (GearSlot.Body, "Body"), (GearSlot.Hands, "Hands"),
        (GearSlot.Legs, "Legs"), (GearSlot.Feet, "Feet"), (GearSlot.Ears, "Earrings"), (GearSlot.Neck, "Necklace"), (GearSlot.Wrists, "Bracelets"),
        (GearSlot.Ring, "Right ring"), (GearSlot.Ring, "Left ring"),
    };

    public string Name = "New plate";
    /// <summary>Item for every place, 0 for none.</summary>
    public uint[] Items = new uint[Places];
    /// <summary>Colors (rows of Stain), 0 for the color the piece has.</summary>
    public uint[] Dye1 = new uint[Places], Dye2 = new uint[Places];

    public bool Empty => Items.All(i => i == 0);

    public void Set(int place, uint item)
    {
        if (Items[place] == item) return;
        (Items[place], Dye1[place], Dye2[place]) = (item, 0, 0);
    }

    /// <summary>Puts a piece where it goes. A second ring goes to the other hand.</summary>
    public void Add(GearSlot slot, uint item)
    {
        var place = Array.FindIndex(Slots, s => s.Slot == slot);
        if (slot == GearSlot.Ring && Items[place] != 0 && Items[place] != item) place++;
        Set(place, item);
    }

    public PlatePlan Copy() => new() { Name = $"{Name} copy", Items = Items.ToArray(), Dye1 = Dye1.ToArray(), Dye2 = Dye2.ToArray() };
}

/// <summary>A dye.</summary>
public sealed record Dye(uint Id, string Name, uint Color, uint Shade, uint Order, uint[] Items);
