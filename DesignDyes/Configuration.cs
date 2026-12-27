using System;
using Dalamud.Configuration;

namespace DesignDyes;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>The panel is folded out next to Glamourer; otherwise only a small button is there.</summary>
    public bool Open = true;
    /// <summary>Color changes also show on the character while the piece is worn.</summary>
    public bool ShowOnMe = true;

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
