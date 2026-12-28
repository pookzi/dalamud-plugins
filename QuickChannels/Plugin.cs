using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace QuickChannels;

/// <summary>"/p" and a space goes to party chat at once, without pressing Enter first.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pchat", OldCommand = "/quickchannels";

    private readonly WindowSystem windows = new("QuickChannels");
    private readonly ChatWatcher watcher;
    private readonly SettingsWindow settings;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        var config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        watcher = new ChatWatcher(config);
        settings = new SettingsWindow(config, watcher);
        windows.AddWindow(settings);

        Svc.Commands.AddHandler(Command, new CommandInfo((_, _) => settings.Toggle()) { HelpMessage = "Open the settings of Quick Channels." });
        // The longer command from before still works.
        Svc.Commands.AddHandler(OldCommand, new CommandInfo((_, _) => settings.Toggle()) { ShowInHelp = false });
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += settings.Toggle;
        watcher.Start();
    }

    public void Dispose()
    {
        watcher.Stop();
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Svc.Commands.RemoveHandler(OldCommand);
        windows.RemoveAllWindows();
    }
}
