using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;

namespace PookziMeter;

/// <summary>
/// Where a frame's centre sits, in units (the screen is always 1080 units high, Y goes up from the middle).
/// EdgeX: -1 = X counts from the left screen edge, 0 = from the middle, 1 = from the right edge (X negative).
/// </summary>
[Serializable]
public class Placement
{
    public int EdgeX;
    public float X;
    public float Y;

    public Placement() { }
    public Placement(int edgeX, float x, float y) { EdgeX = edgeX; X = x; Y = y; }
    public Placement Copy() => new(EdgeX, X, Y);
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool ShowDamage = true, ShowHealing = true;
    /// <summary>What the two lists show. The names are from when each one had a fixed job.</summary>
    public MeterKind DamageKind = MeterKind.Damage, HealingKind = MeterKind.Healing;
    /// <summary>Hide the lists outside of dungeons, trials, raids and other duties.</summary>
    public bool OnlyInDuty;
    /// <summary>Hide the lists outside of fights.</summary>
    public bool OnlyInCombat;
    /// <summary>Hidden with the button or the command; only the button stays.</summary>
    public bool Hidden;
    /// <summary>All fights added up instead of the newest one.</summary>
    public bool DamageOverall, HealingOverall;
    public float Scale = 1f;
    public int Rows = MeterFrame.UsualRows;
    public bool JobColors = true;
    public bool UseAct = true;
    public int ActPort = ActFeed.DefaultPort;
    /// <summary>Moving one list moves the other one too.</summary>
    public bool Linked = true;
    /// <summary>Files the user picked from their own computer; empty for the plugin's own font and bars.</summary>
    public string FontFile = "", BarFile = "";
    /// <summary>Where to look for WoW addons.</summary>
    public string WowFolder = "";
    /// <summary>Moved frames only.</summary>
    public Dictionary<string, Placement> Positions = new();

    /// <summary>The frames can be dragged. Never saved, so the game never starts that way.</summary>
    [JsonIgnore] public bool Moving;

    /// <summary>The lists show made-up names. Never saved either.</summary>
    [JsonIgnore] public bool Trying;

    public void ToggleHidden()
    {
        Hidden ^= true;
        Save();
    }

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
