using Dalamud.Interface.Textures.TextureWraps;

namespace PookziMeter;

internal static class GameIcons
{
    /// <summary>The picture of a game icon, or null when the game has none with this number.</summary>
    public static IDalamudTextureWrap? Get(uint id) =>
        id != 0 && Svc.Textures.TryGetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(id), out var icon) ? icon.GetWrapOrEmpty() : null;
}
