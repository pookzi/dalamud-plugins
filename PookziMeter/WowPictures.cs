using System;
using System.Buffers.Binary;
using System.IO;

namespace PookziMeter;

/// <summary>Reads the two kinds of picture that WoW addons use and Windows can't open: .tga and .blp.</summary>
internal static class WowPictures
{
    public const int MaxSide = 4096;

    /// <summary>Red, green, blue and alpha, one byte each, from the top left.</summary>
    public sealed record Picture(int Width, int Height, byte[] Pixels);

    /// <summary>Width and height from the start of a .tga, .blp or .png file; null when it is something else.</summary>
    public static (int Width, int Height)? Size(string path)
    {
        Span<byte> d = stackalloc byte[24];
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (file.ReadAtLeast(d, d.Length, false) < d.Length) return null;
        var size = Kind(path) switch
        {
            ".tga" when TgaKnown(d) => (BinaryPrimitives.ReadUInt16LittleEndian(d[12..]), BinaryPrimitives.ReadUInt16LittleEndian(d[14..])),
            ".blp" when d.StartsWith("BLP2"u8) => (BinaryPrimitives.ReadInt32LittleEndian(d[12..]), BinaryPrimitives.ReadInt32LittleEndian(d[16..])),
            ".png" when d[1..].StartsWith("PNG"u8) => (BinaryPrimitives.ReadInt32BigEndian(d[16..]), BinaryPrimitives.ReadInt32BigEndian(d[20..])),
            _ => (0, 0),
        };
        return size is ( > 0 and <= MaxSide, > 0 and <= MaxSide) ? size : null;
    }

    public static string Kind(string path) => Path.GetExtension(path).ToLowerInvariant();

    public static Picture Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var picture = Kind(path) switch
        {
            ".tga" => Tga(data),
            ".blp" => Blp(data),
            _ => throw new InvalidDataException("This kind of picture can't be used."),
        };
        return picture;
    }

    private static void CheckSize(int width, int height)
    {
        if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide) throw new InvalidDataException("The picture has a wrong size.");
    }

    // ---- .tga ----

    // Type 2 and 10 hold colors, 3 and 11 only gray; 10 and 11 are packed.
    private static bool TgaKnown(ReadOnlySpan<byte> d) => d[1] == 0 && (d[2], d[16]) is (2 or 10, 24 or 32) or (3 or 11, 8);

    private static Picture Tga(ReadOnlySpan<byte> d)
    {
        if (d.Length < 18 || !TgaKnown(d)) throw new InvalidDataException("This kind of .tga picture can't be used.");
        int width = BinaryPrimitives.ReadUInt16LittleEndian(d[12..]), height = BinaryPrimitives.ReadUInt16LittleEndian(d[14..]);
        CheckSize(width, height);
        var bytes = d[16] / 8;
        var packed = d[2] >= 10;
        bool fromRight = (d[17] & 0x10) != 0, fromTop = (d[17] & 0x20) != 0;
        var at = 18 + d[0];
        var pixels = new byte[width * height * 4];
        var count = width * height;
        for (var i = 0; i < count;)
        {
            int run = count - i;
            var same = false;
            if (packed)
            {
                run = Math.Min(run, (d[at] & 0x7F) + 1);
                same = (d[at++] & 0x80) != 0;
            }
            for (var n = 0; n < run; n++, i++)
            {
                var p = d.Slice(at, bytes);
                if (!same || n == run - 1) at += bytes;
                int x = i % width, y = i / width;
                var to = ((fromTop ? y : height - 1 - y) * width + (fromRight ? width - 1 - x : x)) * 4;
                pixels[to] = p[bytes == 1 ? 0 : 2];
                pixels[to + 1] = p[bytes == 1 ? 0 : 1];
                pixels[to + 2] = p[0];
                pixels[to + 3] = bytes == 4 ? p[3] : (byte)255;
            }
        }
        return new Picture(width, height, pixels);
    }

    // ---- .blp ----

    private static Picture Blp(ReadOnlySpan<byte> d)
    {
        if (d.Length < 148 || !d.StartsWith("BLP2"u8) || BinaryPrimitives.ReadInt32LittleEndian(d[4..]) != 1)
            throw new InvalidDataException("This kind of .blp picture can't be used.");
        int encoding = d[8], alphaBits = d[9], alphaKind = d[10];
        int width = BinaryPrimitives.ReadInt32LittleEndian(d[12..]), height = BinaryPrimitives.ReadInt32LittleEndian(d[16..]);
        CheckSize(width, height);
        var body = d[BinaryPrimitives.ReadInt32LittleEndian(d[20..])..];
        var pixels = new byte[width * height * 4];
        switch (encoding)
        {
            case 1: Palette(body, d.Slice(148, 1024), pixels, width * height, alphaBits); break;
            case 2: Blocks(body, pixels, width, height, alphaBits, alphaKind); break;
            case 3:
                for (var i = 0; i < pixels.Length; i += 4)
                    (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (body[i + 2], body[i + 1], body[i], alphaBits == 0 ? (byte)255 : body[i + 3]);
                break;
            default: throw new InvalidDataException("This kind of .blp picture can't be used.");
        }
        return new Picture(width, height, pixels);
    }

    /// <summary>One byte per pixel picks one of 256 colors; the alpha of all pixels comes after that.</summary>
    private static void Palette(ReadOnlySpan<byte> body, ReadOnlySpan<byte> colors, Span<byte> pixels, int count, int alphaBits)
    {
        for (var i = 0; i < count; i++)
        {
            var c = colors.Slice(body[i] * 4, 4);
            var to = i * 4;
            (pixels[to], pixels[to + 1], pixels[to + 2]) = (c[2], c[1], c[0]);
            pixels[to + 3] = alphaBits switch
            {
                1 => (byte)((body[count + i / 8] >> (i % 8) & 1) * 255),
                4 => (byte)((body[count + i / 2] >> (i % 2 * 4) & 15) * 17),
                8 => body[count + i],
                _ => 255,
            };
        }
    }

    /// <summary>DXT1, DXT3 and DXT5: blocks of 4 x 4 pixels.</summary>
    private static void Blocks(ReadOnlySpan<byte> body, Span<byte> pixels, int width, int height, int alphaBits, int alphaKind)
    {
        var hasAlphaBlock = alphaBits > 1;
        var size = hasAlphaBlock ? 16 : 8;
        var at = 0;
        Span<int> red = stackalloc int[4], green = stackalloc int[4], blue = stackalloc int[4], alpha = stackalloc int[8];
        for (var by = 0; by < height; by += 4)
        for (var bx = 0; bx < width; bx += 4, at += size)
        {
            var block = body.Slice(at, size);
            var color = hasAlphaBlock ? block[8..] : block;
            int a = BinaryPrimitives.ReadUInt16LittleEndian(color), b = BinaryPrimitives.ReadUInt16LittleEndian(color[2..]);
            (red[0], green[0], blue[0]) = Unpack(a);
            (red[1], green[1], blue[1]) = Unpack(b);
            var four = hasAlphaBlock || a > b;
            foreach (var c in (ReadOnlySpan<int>)[2, 3])
            {
                red[c] = Mix(red, c, four);
                green[c] = Mix(green, c, four);
                blue[c] = Mix(blue, c, four);
            }
            var picks = BinaryPrimitives.ReadUInt32LittleEndian(color[4..]);

            var alphaBlock = hasAlphaBlock ? BinaryPrimitives.ReadUInt64LittleEndian(block) : 0;
            if (hasAlphaBlock && alphaKind == 7)
            {
                alpha[0] = block[0];
                alpha[1] = block[1];
                for (var i = 2; i < 8; i++)
                    alpha[i] = alpha[0] > alpha[1] ? ((8 - i) * alpha[0] + (i - 1) * alpha[1]) / 7
                        : i < 6 ? ((6 - i) * alpha[0] + (i - 1) * alpha[1]) / 5 : i == 6 ? 0 : 255;
            }
            for (var i = 0; i < 16; i++)
            {
                int x = bx + i % 4, y = by + i / 4;
                if (x >= width || y >= height) continue;
                var pick = (int)(picks >> (i * 2) & 3);
                var to = (y * width + x) * 4;
                (pixels[to], pixels[to + 1], pixels[to + 2]) = ((byte)red[pick], (byte)green[pick], (byte)blue[pick]);
                pixels[to + 3] = !hasAlphaBlock ? (byte)(!four && pick == 3 && alphaBits == 1 ? 0 : 255)
                    : alphaKind == 7 ? (byte)alpha[(int)(alphaBlock >> (16 + i * 3) & 7)]
                    : (byte)((alphaBlock >> (i * 4) & 15) * 17);
            }
        }
    }

    private static (int, int, int) Unpack(int c) => ((c >> 11) * 255 / 31, (c >> 5 & 63) * 255 / 63, (c & 31) * 255 / 31);

    private static int Mix(ReadOnlySpan<int> v, int which, bool four) =>
        four ? which == 2 ? (2 * v[0] + v[1]) / 3 : (v[0] + 2 * v[1]) / 3
        : which == 2 ? (v[0] + v[1]) / 2 : 0;
}
