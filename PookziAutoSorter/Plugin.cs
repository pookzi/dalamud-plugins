using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using PookziAutoSorter.Suite;

namespace PookziAutoSorter;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pmods";

    private readonly WindowSystem windows = new("PookziAutoSorter");
    private readonly SettingsWindow settings;
    private readonly IModule module;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        // Only now: the module asks for Penumbra as soon as it is made, and that goes through Svc.
        module = new PookziAutoSorter.AutoSorter.AutoSorterModule();
        settings = new SettingsWindow(module);
        windows.AddWindow(settings);
        module.Initialize(new ModuleHost { Windows = windows, OpenSettings = _ => settings.IsOpen = true });
        module.Enable();

        Svc.Commands.AddHandler(Command, new CommandInfo((_, _) => settings.Toggle()) { HelpMessage = "Open the settings." });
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
        module.Disable();
        module.Dispose();
        windows.RemoveAllWindows();
    }

    private sealed class SettingsWindow : Window
    {
        private readonly IModule module;

        public SettingsWindow(IModule module) : base("Pookzi\u0027s Auto-Sorter###PookziAutoSorter_settings")
        {
            this.module = module;
            Size = new System.Numerics.Vector2(560, 460);
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        public override void Draw() => module.DrawSettings();
        public override void OnClose() => module.OnSuiteWindowClosed();
    }
}
