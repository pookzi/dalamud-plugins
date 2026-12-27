using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace QuickChannels;

internal sealed class SettingsWindow : Window
{
    private readonly Configuration config;
    private readonly ChatWatcher watcher;

    public SettingsWindow(Configuration config, ChatWatcher watcher) : base("Quick Channels###quick_channels_settings")
    {
        this.config = config;
        this.watcher = watcher;
        Size = new Vector2(460, 260);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var changed = ImGui.Checkbox("Switch channel as soon as I type a channel command and a space", ref config.On);
        ImGui.BeginDisabled(!config.On);
        changed |= ImGui.Checkbox("/r and a space answers the last person who whispered me", ref config.Reply);
        ImGui.EndDisabled();
        if (changed) config.Save();

        ImGui.Separator();
        ImGui.TextWrapped("Works with the short and the long commands: /p, /s, /a, /y, /sh, /fc, /l1 to /l8, /cwl1 to /cwl8, /n, /pt and /e. For a whisper, type /t First Last@World and a space.");
        if (watcher.Problem == null) return;
        ImGui.Separator();
        ImGui.TextWrapped("Quick Channels stopped after an error. Chat itself still works as always. Please report this:");
        ImGui.TextWrapped(watcher.Problem);
    }
}
