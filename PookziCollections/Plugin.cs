using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace PookziCollections;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pcol", OldCommand = "/pookzicollections";

    private readonly WindowSystem windows = new("PookziCollections");
    private readonly Collections collections;
    private readonly SettingsWindow settings;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        collections = new Collections(Configuration.Load());
        settings = new SettingsWindow(collections);
        windows.AddWindow(collections.Window);
        windows.AddWindow(settings);

        Svc.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open your collections. Add mounts, minions, emotes or glamour to open that page, or settings.",
        });
        // The longer command from before still works.
        Svc.Commands.AddHandler(OldCommand, new CommandInfo(OnCommand) { ShowInHelp = false });
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += settings.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += collections.Window.Toggle;
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().ToLowerInvariant() == "settings") settings.Toggle();
        else collections.Open(args);
    }

    public void Dispose()
    {
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= settings.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= collections.Window.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Svc.Commands.RemoveHandler(OldCommand);
        windows.RemoveAllWindows();
        collections.Dispose();
    }

    private sealed class SettingsWindow : Window
    {
        private readonly Collections collections;

        public SettingsWindow(Collections collections) : base("Pookzi's Collections###PookziCollections_settings")
        {
            this.collections = collections;
            Size = new System.Numerics.Vector2(520, 230);
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        public override void Draw() => collections.DrawSettings();
    }
}
