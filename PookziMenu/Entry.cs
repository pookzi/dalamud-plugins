using System.Numerics;
using SlotType = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;

namespace PookziMenu;

internal enum Group { Jobs, Emotes, Mounts, Items, Travel, Other }

/// <summary>One icon in a list. Role and Order only matter for jobs: which row, and the game's own order in it.</summary>
internal readonly record struct Entry(SlotType Type, uint Id, uint Icon, string Name, string Count, int Role = 0, int Order = 0, uint Job = 0);

internal static class Names
{
    public static readonly string[] Groups = { "Jobs", "Emotes", "Mounts", "Items", "Travel", "Other" };
    public static readonly string[] Roles = { "Tank", "Melee", "Phys ranged", "Caster", "Healer", "Crafting", "Gathering", "Other" };
    /// <summary>For the names of the rows: tanks blue, melee red, phys ranged orange, casters purple, healers green.</summary>
    public static readonly Vector4[] RoleColors =
    {
        Theme.Hex(0x5B92FF), Theme.Hex(0xFF5A55), Theme.Hex(0xFFA13D), Theme.Hex(0xBB7BFF), Theme.Hex(0x62D96B),
        Theme.White, Theme.White, Theme.White,
    };
    /// <summary>The same for the job buttons, dark like the tiles in the game's own job list.</summary>
    public static readonly Vector4[] TileColors =
    {
        Theme.Hex(0x1E3A7E), Theme.Hex(0x7A1A1C), Theme.Hex(0x9A4E0C), Theme.Hex(0x55247F), Theme.Hex(0x1F5A28),
        Theme.Hex(0x34343A), Theme.Hex(0x34343A), Theme.Hex(0x34343A),
    };
}
