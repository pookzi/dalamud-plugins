using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace PookziCollections;

/// <summary>Game icons and the size of text.</summary>
public static class Gfx
{
    // Slight zoom on icons, the way WoW crops the default bevel off spell icons.
    private static readonly Vector2 UvMin = new(0.07f, 0.07f);
    private static readonly Vector2 UvMax = new(0.93f, 0.93f);

    public static uint Col(float r, float g, float b, float a) =>
        ImGui.ColorConvertFloat4ToU32(new Vector4(r, g, b, a));

    public static uint Col(Vector4 c, float alphaMul = 1f) =>
        ImGui.ColorConvertFloat4ToU32(c with { W = c.W * alphaMul });

    public static void Icon(ImDrawListPtr dl, uint iconId, Vector2 min, Vector2 max, uint tint)
    {
        var tex = GameIcon(iconId);
        if (tex == null)
        {
            dl.AddRectFilled(min, max, Col(0.1f, 0.1f, 0.1f, 1f));
            return;
        }
        dl.AddImage(tex.Handle, min, max, UvMin, UvMax, tint);
    }

    /// <summary>
    /// A game icon, or null when the game has none with this number. High quality items are given by the game as
    /// their icon + 1,000,000, which is not a file of its own.
    /// </summary>
    public static IDalamudTextureWrap? GameIcon(uint iconId)
    {
        if (iconId == 0) return null;
        var hq = iconId >= 1_000_000;
        var lookup = new GameIconLookup(hq ? iconId % 1_000_000 : iconId, hq);
        if (Svc.Textures.TryGetFromGameIcon(lookup, out var icon) ||
            hq && Svc.Textures.TryGetFromGameIcon(new GameIconLookup(iconId % 1_000_000), out icon))
            return icon.GetWrapOrEmpty();
        return null;
    }

    public static Vector2 TextSize(string text, float fontSize) =>
        ImGui.CalcTextSize(text) * (fontSize / ImGui.GetFontSize());
}
