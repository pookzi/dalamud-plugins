using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;

namespace PookziMenu;

/// <summary>
/// Where the buttons' centre sits, in units (the screen is always 1080 units high, Y goes up from the middle).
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
}

/// <summary>Something in the menu: the type and id a hotbar slot would have, and the button it belongs to.</summary>
[Serializable]
public class MenuItem
{
    public byte Type;
    public uint Id;
    public int Group;
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>What the user added.</summary>
    public List<MenuItem> Items = new();
    /// <summary>Jobs that were taken out of the menu, by their number.</summary>
    public List<uint> HiddenJobs = new();
    /// <summary>Buttons that are switched off, by their place in the row.</summary>
    public List<int> HiddenButtons = new();
    /// <summary>Does a list stay open after a click?</summary>
    public bool StayEmotes = true, StayAll;
    public float Scale = 1f;
    /// <summary>Null until the buttons are moved.</summary>
    public Placement? Place;

    /// <summary>The buttons can be dragged. Never saved, so the game never starts that way.</summary>
    [JsonIgnore] public bool Moving;

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
