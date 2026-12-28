using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace DesignDyes;

/// <summary>Advanced dyes with color pickers for saved Glamourer designs, in a panel next to Glamourer's Designs tab.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pdye", OldCommand = "/designdyes";

    private readonly WindowSystem windows = new("DesignDyes");
    private readonly GlamourerFinder finder = new();
    private readonly SettingsWindow settings;
    private readonly ICallGateSubscriber<object?> glamourerDisposed;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        var config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        settings = new SettingsWindow(config, finder);
        windows.AddWindow(settings);
        windows.AddWindow(new DesignDyesWindow(config, finder));

        glamourerDisposed = pluginInterface.GetIpcSubscriber<object?>("Glamourer.Disposed");
        glamourerDisposed.Subscribe(finder.Drop);

        Svc.Commands.AddHandler(Command, new CommandInfo((_, _) => settings.Toggle()) { HelpMessage = "Open the settings of Design Dyes." });
        // The longer command from before still works.
        Svc.Commands.AddHandler(OldCommand, new CommandInfo((_, _) => settings.Toggle()) { ShowInHelp = false });

        // The panel is only there while Glamourer's own window is, so Glamourer decides about GPose and cutscenes.
        pluginInterface.UiBuilder.DisableAutomaticUiHide = true;
        pluginInterface.UiBuilder.DisableUserUiHide = true;
        pluginInterface.UiBuilder.DisableCutsceneUiHide = true;
        pluginInterface.UiBuilder.DisableGposeUiHide = true;

        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += settings.Toggle;
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Svc.Commands.RemoveHandler(OldCommand);
        glamourerDisposed.Unsubscribe(finder.Drop);
        windows.RemoveAllWindows();
        finder.Drop();
    }
}
