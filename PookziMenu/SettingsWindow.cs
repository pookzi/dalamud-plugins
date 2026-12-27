using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PookziMenu;

internal sealed class SettingsWindow : Window
{
    private readonly Configuration config;
    private readonly PickerWindow picker;
    private readonly HudFrame[] frames;

    public SettingsWindow(Configuration config, PickerWindow picker, params HudFrame[] frames)
        : base("Pookzi's Menu Bar###pookzi_menu_settings")
    {
        this.config = config;
        this.picker = picker;
        this.frames = frames;
        Size = new Vector2(440, 420);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnClose() => config.Moving = false;

    public override void Draw()
    {
        ImGui.Checkbox("Move the buttons (drag them, right-click to put them back)", ref config.Moving);
        if (ImGui.SliderFloat("Size", ref config.Scale, 0.6f, 2f, "%.2f"))
            Theme.UserScale = config.Scale = Math.Clamp(config.Scale, 0.5f, 3f);
        var changed = ImGui.IsItemDeactivatedAfterEdit();
        changed |= ImGui.Checkbox("Keep the emotes open after a click", ref config.StayEmotes);
        changed |= ImGui.Checkbox("Keep every list open after a click", ref config.StayAll);

        ImGui.Separator();
        ImGui.TextDisabled("Buttons:");
        for (var i = 0; i < Names.Groups.Length; i++)
        {
            if (i % 3 != 0) ImGui.SameLine(i % 3 * 120 * ImGui.GetIO().FontGlobalScale);
            var on = !config.HiddenButtons.Contains(i);
            if (!ImGui.Checkbox(Names.Groups[i], ref on)) continue;
            if (on) config.HiddenButtons.Remove(i); else config.HiddenButtons.Add(i);
            changed = true;
        }
        if (changed) config.Save();

        ImGui.Separator();
        if (ImGui.Button("Add things to the menu")) picker.Show(Group.Emotes);
        ImGui.TextWrapped("Your jobs are there already, one for every job you have a gear set for. For the rest, press the + in an open list, or drag something from the game onto a button. Right-click something in a list to take it out.");
        foreach (var f in frames)
            if (f.Failed && f.LastError != null)
            {
                ImGui.TextWrapped($"{f.Label} stopped. Please report this:");
                ImGui.TextWrapped(f.LastError);
            }
    }
}
