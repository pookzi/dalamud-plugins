using System;
using System.Numerics;

namespace DesignDyes;

/// <summary>
/// One color row the way Glamourer keeps it: colors as the picker shows them (square root of what the material stores),
/// numbers that a kind of material doesn't have are NaN.
/// </summary>
public struct DyeRow
{
    public const int Rows = 32;
    public const int HalvesPerRow = 32;
    public const int TableHalves = Rows * HalvesPerRow;
    public const int TableBytes = TableHalves * 2;

    public Vector3 Diffuse, Specular, Emissive;
    public float SpecularStrength, GlossStrength;                         // Legacy materials
    public float Roughness, Metalness, Sheen, SheenTint, SheenAperture;   // Dawntrail materials
    public float Exposure, Anisotropy, SphereMapMask;
    public ushort SphereMapIndex;

    /// <summary>Reads a row out of a material's color table, exactly like Glamourer's ColorRow.From.</summary>
    public static DyeRow From(ReadOnlySpan<Half> table, int row, bool dawntrail)
    {
        var r = table.Slice(row * HalvesPerRow, HalvesPerRow);
        var n = float.NaN;
        return new DyeRow
        {
            Diffuse = Root(r, 0),
            Specular = Root(r, 4),
            Emissive = Root(r, 8),
            GlossStrength = dawntrail ? n : (float)r[3],
            SpecularStrength = dawntrail ? n : (float)r[7],
            Exposure = dawntrail ? (float)r[11] : n,
            Sheen = dawntrail ? (float)r[12] : n,
            SheenTint = dawntrail ? (float)r[13] : n,
            SheenAperture = dawntrail ? (float)r[14] : n,
            Roughness = dawntrail ? (float)r[16] : n,
            Metalness = dawntrail ? (float)r[18] : n,
            Anisotropy = dawntrail ? (float)r[19] : n,
            SphereMapMask = dawntrail ? (float)r[21] : n,
            SphereMapIndex = dawntrail ? (ushort)(float)r[27] : ushort.MaxValue,
        };
    }

    /// <summary>Writes this row into a color table; NaN numbers leave the table as it is.</summary>
    public readonly void Apply(Span<Half> table, int row, bool dawntrail)
    {
        var r = table.Slice(row * HalvesPerRow, HalvesPerRow);
        Square(r, 0, Diffuse);
        Square(r, 4, Specular);
        Square(r, 8, Emissive);
        if (!dawntrail)
        {
            Put(r, 3, GlossStrength);
            Put(r, 7, SpecularStrength);
            return;
        }
        Put(r, 11, Exposure);
        Put(r, 12, Sheen);
        Put(r, 13, SheenTint);
        Put(r, 14, SheenAperture);
        Put(r, 16, Roughness);
        Put(r, 18, Metalness);
        Put(r, 19, Anisotropy);
        Put(r, 21, SphereMapMask);
        if (SphereMapIndex != ushort.MaxValue) r[27] = (Half)(float)SphereMapIndex;
    }

    /// <summary>This row, with every number it doesn't set taken from <paramref name="under"/>.</summary>
    public readonly DyeRow Over(in DyeRow under)
    {
        var r = this;
        r.SpecularStrength = Pick(SpecularStrength, under.SpecularStrength);
        r.GlossStrength = Pick(GlossStrength, under.GlossStrength);
        r.Roughness = Pick(Roughness, under.Roughness);
        r.Metalness = Pick(Metalness, under.Metalness);
        r.Sheen = Pick(Sheen, under.Sheen);
        r.SheenTint = Pick(SheenTint, under.SheenTint);
        r.SheenAperture = Pick(SheenAperture, under.SheenAperture);
        r.Exposure = Pick(Exposure, under.Exposure);
        r.Anisotropy = Pick(Anisotropy, under.Anisotropy);
        r.SphereMapMask = Pick(SphereMapMask, under.SphereMapMask);
        if (r.SphereMapIndex == ushort.MaxValue) r.SphereMapIndex = under.SphereMapIndex;
        return r;
    }

    private static float Pick(float a, float b) => float.IsNaN(a) ? b : a;

    private static void Put(Span<Half> r, int i, float v)
    {
        if (!float.IsNaN(v)) r[i] = (Half)v;
    }

    private static Vector3 Root(ReadOnlySpan<Half> r, int i) =>
        new(MathF.Sqrt(MathF.Abs((float)r[i])), MathF.Sqrt(MathF.Abs((float)r[i + 1])), MathF.Sqrt(MathF.Abs((float)r[i + 2])));

    private static void Square(Span<Half> r, int i, Vector3 v)
    {
        r[i] = (Half)(v.X * v.X);
        r[i + 1] = (Half)(v.Y * v.Y);
        r[i + 2] = (Half)(v.Z * v.Z);
    }
}
