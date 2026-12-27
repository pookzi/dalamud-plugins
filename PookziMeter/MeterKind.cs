using System;

namespace PookziMeter;

/// <summary>What a list can show. Saved as a number, so only add at the end.</summary>
public enum MeterKind { Damage, Healing, Taken, Overheal, Deaths }

internal static class MeterKinds
{
    public static readonly MeterKind[] All = Enum.GetValues<MeterKind>();

    public static string Title(this MeterKind kind) => kind switch
    {
        MeterKind.Healing => "Healing Done",
        MeterKind.Taken => "Damage Taken",
        MeterKind.Overheal => "Overhealing",
        MeterKind.Deaths => "Deaths",
        _ => "Damage Done",
    };

    public static double Amount(this MeterTally t, MeterKind kind) => kind switch
    {
        MeterKind.Healing => t.Healing,
        MeterKind.Taken => t.Taken,
        MeterKind.Overheal => t.Overheal,
        MeterKind.Deaths => t.Deaths,
        _ => t.Damage,
    };
}
