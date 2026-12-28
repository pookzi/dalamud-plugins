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

/// <summary>Which way a list opens from the buttons. Auto: to the left in the right half of the screen, to the right in the left half.</summary>
public enum ListSide { Auto, Left, Right }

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
    /// <summary>Only the icons, without the names under the buttons.</summary>
    public bool HideNames;
    /// <summary>Does a list stay open after a click?</summary>
    public bool StayEmotes = true, StayAll;
    /// <summary>Which way the lists open.</summary>
    public ListSide Side;
    public float Scale = 1f;
    /// <summary>Null until the buttons are moved.</summary>
    public Placement? Place;

    /// <summary>The two reminders.</summary>
    public bool FoodReminder = true, PotReminder = true;
    /// <summary>Also in old Extreme and Savage duties, below the highest level.</summary>
    public bool OldDuties;
    /// <summary>Remind when the food has this little left, or there are this few pots.</summary>
    public int FoodMinutes = 10, PotsLow = 10;
    /// <summary>By job: the food that was eaten last.</summary>
    public Dictionary<uint, uint> LastFood = new();
    /// <summary>Null until a reminder is moved.</summary>
    public Placement? FoodPlace, PotsPlace;

    /// <summary>The buttons can be dragged. Never saved, so the game never starts that way.</summary>
    [JsonIgnore] public bool Moving;

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
