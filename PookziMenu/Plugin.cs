using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace PookziMenu;

/// <summary>A row of buttons for jobs, emotes, mounts, items, travel and the rest. It only does what a click on a hotbar would do.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pmenu", OldCommand = "/pookzimenu";

    private readonly WindowSystem windows = new("PookziMenu");
    private readonly MenuBar bar;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        bar = new MenuBar(pluginInterface.GetPluginConfig() as Configuration ?? new Configuration());

        foreach (var window in bar.Windows) windows.AddWindow(window);
        windows.AddWindow(bar.Settings);
        Svc.Commands.AddHandler(Command, new CommandInfo((_, _) => bar.Settings.Toggle()) { HelpMessage = "Open the settings of the menu bar." });
        // The longer command from before still works.
        Svc.Commands.AddHandler(OldCommand, new CommandInfo((_, _) => bar.Settings.Toggle()) { ShowInHelp = false });
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += bar.Settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += bar.Settings.Toggle;
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= bar.Settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= bar.Settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Svc.Commands.RemoveHandler(OldCommand);
        windows.RemoveAllWindows();
        bar.Dispose();
    }
}
