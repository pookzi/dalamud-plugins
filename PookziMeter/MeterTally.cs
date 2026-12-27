using System.Collections.Generic;

namespace PookziMeter;

/// <summary>One person's totals in a fight.</summary>
internal sealed class MeterTally
{
    public string Name = "";
    public uint Job;
    public bool IsSelf;
    public double Damage;
    /// <summary>Without overhealing.</summary>
    public double Healing;
    public double Overheal;
    /// <summary>Damage this person took.</summary>
    public double Taken;
    public int Deaths;
    /// <summary>By ability, see <see cref="AbilityTally.Key"/>. Only our own count fills this; ACT shares totals only.</summary>
    public readonly Dictionary<uint, AbilityTally> Abilities = new();
    /// <summary>What hit this person, counted as damage. Only our own count, too.</summary>
    public readonly Dictionary<uint, AbilityTally> Hurts = new();
    /// <summary>Every death, oldest first. Only our own count, too.</summary>
    public readonly List<Death> Falls = new();
}

/// <summary>One death. At: seconds into the fight. Ability: the last thing that hit, null when nothing did.</summary>
internal readonly record struct Death(double At, uint? Ability, double Amount);

/// <summary>What one ability did for one person in a fight.</summary>
internal sealed class AbilityTally
{
    /// <summary>Added to a status id, for damage or healing over time. Without it the key is an action id.</summary>
    public const uint OverTime = 0x80000000;
    /// <summary>Damage an attacker took from hitting somebody.</summary>
    public const uint Reflected = 0x40000000;

    public uint Key;
    /// <summary>Healing is what was needed, Overheal what went to waste.</summary>
    public double Damage, Healing, Overheal;
    public int DamageHits, DamageCrits, DamageDirects, HealHits, HealCrits;
}
