namespace DesignDyes;

/// <summary>A place on the character whose materials can be colored, numbered the way Glamourer saves it.</summary>
public sealed record DyeSlot(string Label, string EquipSlot, byte DrawObject, byte Index, string Suffix)
{
    public const byte Human = 1, MainHand = 2, OffHand = 3;

    public bool IsWeapon => DrawObject != Human;
    public bool IsGlasses => DrawObject == Human && Index == 16;
    public bool IsBody => DrawObject == Human && Index is >= 10 and < 16;

    public uint Key(int material, int row) =>
        (uint)DrawObject << 24 | (uint)Index << 16 | (uint)material << 8 | (uint)row;

    /// <summary>The appearance setting a design has to apply for this slot to be part of it.</summary>
    public string Customize => Index switch { 10 => "Hairstyle", 11 => "Face", _ => "TailShape" };

    public bool Owns(uint key) => key >> 16 == ((uint)DrawObject << 8 | Index);

    public static readonly DyeSlot[] All =
    {
        new("Main hand", "MainHand", MainHand, 0, ""),
        new("Off hand", "OffHand", OffHand, 0, ""),
        new("Head", "Head", Human, 0, "met"),
        new("Body", "Body", Human, 1, "top"),
        new("Hands", "Hands", Human, 2, "glv"),
        new("Legs", "Legs", Human, 3, "dwn"),
        new("Feet", "Feet", Human, 4, "sho"),
        new("Ears", "Ears", Human, 5, "ear"),
        new("Neck", "Neck", Human, 6, "nek"),
        new("Wrists", "Wrists", Human, 7, "wrs"),
        new("Right ring", "RFinger", Human, 8, "rir"),
        new("Left ring", "LFinger", Human, 9, "ril"),
        new("Glasses", "Glasses", Human, 16, "met"),
        new("Hair", "", Human, 10, ""),
        new("Face", "", Human, 11, ""),
        new("Tail / ears", "", Human, 12, ""),
    };
}

/// <summary>What a design puts in a slot. Name is empty when it isn't known.</summary>
public readonly record struct Gear(bool Applied, string Name, ushort Set, ushort Weapon, byte Variant, byte Stain1, byte Stain2);
