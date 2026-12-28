using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace PookziMeter;

/// <summary>Damage, healing and more for the party. Only reads; nothing is sent to the game or the internet.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pmeter", OldCommand = "/pookzimeter";

    private readonly WindowSystem windows = new("PookziMeter");
    private readonly Meter meter;
    private readonly Configuration config;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        meter = new Meter(config);

        foreach (var list in meter.Lists) windows.AddWindow(list);
        windows.AddWindow(meter.Settings);
        Svc.Commands.AddHandler(Command, new CommandInfo(OnCommand) { HelpMessage = "Hide or show the damage meter. '/pmeter set' opens the settings." });
        // The longer command from before still works.
        Svc.Commands.AddHandler(OldCommand, new CommandInfo((_, _) => meter.Settings.Toggle()) { ShowInHelp = false });
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += meter.Settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += meter.Settings.Toggle;
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().StartsWith("set", System.StringComparison.OrdinalIgnoreCase)) meter.Settings.Toggle();
        else config.ToggleHidden();
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= meter.Settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= meter.Settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Svc.Commands.RemoveHandler(OldCommand);
        windows.RemoveAllWindows();
        meter.Dispose();
    }
}
