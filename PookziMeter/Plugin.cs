using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace PookziMeter;

/// <summary>Damage Done and Healing Done for the party. Only reads; nothing is sent to the game or the internet.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pookzimeter";

    private readonly WindowSystem windows = new("PookziMeter");
    private readonly Meter meter;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        meter = new Meter(pluginInterface.GetPluginConfig() as Configuration ?? new Configuration());

        foreach (var list in meter.Lists) windows.AddWindow(list);
        windows.AddWindow(meter.Settings);
        Svc.Commands.AddHandler(Command, new CommandInfo((_, _) => meter.Settings.Toggle()) { HelpMessage = "Open the settings of the damage meter." });
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += meter.Settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += meter.Settings.Toggle;
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= meter.Settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= meter.Settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        windows.RemoveAllWindows();
        meter.Dispose();
    }
}
