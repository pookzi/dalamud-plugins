using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace DesignDyes;

public sealed class SettingsWindow : Window
{
    private readonly Configuration config;
    private readonly GlamourerFinder finder;

    public SettingsWindow(Configuration config, GlamourerFinder finder) : base("Design Dyes###design_dyes_settings")
    {
        this.config = config;
        this.finder = finder;
        Size = new Vector2(480, 220);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        ImGui.TextWrapped("Open Glamourer, go to Designs and pick one design. The color panel is next to Glamourer's window.");
        ImGui.Spacing();

        var changed = ImGui.Checkbox("Keep the panel folded out", ref config.Open);
        changed |= ImGui.Checkbox("Show color changes on my character while I wear a piece of the open design", ref config.ShowOnMe);
        if (changed) config.Save();

        ImGui.Separator();
        if (finder.Problem.Length > 0)
        {
            ImGui.TextWrapped("This Glamourer version works differently inside, so the panel is off until Design Dyes is updated. Nothing in your designs was changed. Please report this:");
            ImGui.TextWrapped(finder.Problem);
        }
        else
            ImGui.TextDisabled(finder.Link is { } link
                ? $"Connected to Glamourer {link.Assembly.GetName().Version}"
                : "Waiting for Glamourer");
    }
}
