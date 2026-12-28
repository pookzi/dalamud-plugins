using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PookziMenu;

internal sealed class SettingsWindow : Window
{
    private readonly Configuration config;
    private readonly PickerWindow picker;
    private readonly FoodReminder food;
    private readonly PotsReminder pots;
    private readonly HudFrame[] frames;

    public SettingsWindow(Configuration config, PickerWindow picker, FoodReminder food, PotsReminder pots, params HudFrame[] frames)
        : base("Pookzi's Menu Bar###pookzi_menu_settings")
    {
        this.config = config;
        this.picker = picker;
        this.food = food;
        this.pots = pots;
        this.frames = frames;
        Size = new Vector2(440, 680);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    private bool SideButton(string label, ListSide side)
    {
        ImGui.SameLine();
        var clicked = ImGui.RadioButton(label, config.Side == side);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("At the edge of the screen a list always stays on the screen, so move the buttons away from the edge to give it room.");
        if (clicked) config.Side = side;
        return clicked;
    }

    public override void OnClose() => config.Moving = false;

    public override void Draw()
    {
        ImGui.Checkbox("Move the buttons and reminders (drag them, right-click to put one back)", ref config.Moving);
        if (ImGui.SliderFloat("Size", ref config.Scale, 0.6f, 2f, "%.2f"))
            Theme.UserScale = config.Scale = Math.Clamp(config.Scale, 0.5f, 3f);
        var changed = ImGui.IsItemDeactivatedAfterEdit();
        changed |= ImGui.Checkbox("Only icons, no names under the buttons", ref config.HideNames);
        changed |= ImGui.Checkbox("Keep the emotes open after a click", ref config.StayEmotes);
        changed |= ImGui.Checkbox("Keep every list open after a click", ref config.StayAll);

        ImGui.TextUnformatted("Lists open:");
        changed |= SideButton("Automatic", ListSide.Auto);
        changed |= SideButton("To the left", ListSide.Left);
        changed |= SideButton("To the right", ListSide.Right);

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
        Reminders();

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

    private void Reminders()
    {
        ImGui.TextDisabled("Reminders:");
        var changed = ImGui.Checkbox("Food: in high-end duties, when you have none or it runs out soon", ref config.FoodReminder);
        ImGui.SliderInt("Minutes left##food", ref config.FoodMinutes, 1, 30);
        changed |= ImGui.IsItemDeactivatedAfterEdit();
        changed |= ImGui.Checkbox("Pots: when you join a party, it fills up or you enter a high-end duty", ref config.PotReminder);
        ImGui.SliderInt("Pots left##pots", ref config.PotsLow, 1, 50);
        changed |= ImGui.IsItemDeactivatedAfterEdit();
        changed |= ImGui.Checkbox("Also in old Extreme and Savage duties, below the highest level", ref config.OldDuties);
        if (changed) config.Save();

        if (ImGui.Button(food.TestLeft > 0 ? $"Stop ({food.TestLeft})###foodtest" : "Test food reminder###foodtest")) food.Test();
        ImGui.SameLine();
        if (ImGui.Button(pots.TestLeft > 0 ? $"Stop ({pots.TestLeft})###pottest" : "Test pot reminder###pottest")) pots.Test();
        ImGui.TextWrapped("Click the food reminder to eat, also during a test (it eats for real). Right-click it for another food. Click the pot reminder to hide it; it never uses a pot.");
    }
}
