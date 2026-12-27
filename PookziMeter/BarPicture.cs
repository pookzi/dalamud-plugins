using System;

namespace PookziMeter;

/// <summary>The white picture that every bar is tinted from: bright in the middle, darker towards all four edges.</summary>
internal static class BarPicture
{
    public const int Width = 256, Height = 32;

    public static byte[] Paint()
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            var up = Edge(MathF.Min(y, Height - 1 - y) / 13f);
            var side = Edge(MathF.Min(x, Width - 1 - x) / 20f);
            var light = (byte)(255f * 0.95f * (0.42f + 0.58f * up) * (0.62f + 0.38f * side));
            var at = (y * Width + x) * 4;
            pixels[at] = pixels[at + 1] = pixels[at + 2] = light;
            pixels[at + 3] = 255;
        }
        return pixels;
    }

    /// <summary>0 at the edge, 1 from where the shade ends, with a soft bend in between.</summary>
    private static float Edge(float way)
    {
        way = 1f - Math.Clamp(way, 0f, 1f);
        return 1f - way * way;
    }
}
