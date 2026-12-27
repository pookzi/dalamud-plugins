using System;
using Dalamud.Configuration;

namespace QuickChannels;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool On = true;
    /// <summary>"/r" and a space aims at the last person who whispered.</summary>
    public bool Reply = true;

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
