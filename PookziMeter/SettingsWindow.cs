using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PookziMeter;

internal sealed class SettingsWindow : Window
{
    private readonly Configuration config;
    private readonly MeterData data;
    private readonly ActFeed act;
    private readonly StylePicker picker;
    private readonly MeterFrame[] frames;

    public SettingsWindow(Configuration config, MeterData data, ActFeed act, OwnStyle style, params MeterFrame[] frames)
        : base("Pookzi's Damage Meter###pookzi_meter_settings")
    {
        this.config = config;
        this.data = data;
        this.act = act;
        picker = new StylePicker(config, style);
        this.frames = frames;
        Size = new Vector2(480, 620);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnClose() => config.Moving = picker.Trying = false;

    public override void Draw()
    {
        ImGui.Checkbox("Move the lists (drag them, right-click one to put it back)", ref config.Moving);
        var changed = ImGui.Checkbox($"First list ({config.DamageKind.Title()})###first", ref config.ShowDamage);
        changed |= ImGui.Checkbox($"Second list ({config.HealingKind.Title()})###second", ref config.ShowHealing);
        changed |= ImGui.Checkbox("Hide both (/pmeter, or the small button next to the time)", ref config.Hidden);
        changed |= ImGui.Checkbox("Only show them inside duties", ref config.OnlyInDuty);
        changed |= ImGui.Checkbox("Only show them in combat, and 20 seconds after", ref config.OnlyInCombat);
        changed |= ImGui.Checkbox("Link the two lists, so they move together", ref config.Linked);
        if (ImGui.SliderFloat("Size", ref config.Scale, 0.6f, 2f, "%.2f"))
            Theme.UserScale = config.Scale = Math.Clamp(config.Scale, 0.5f, 3f);
        changed |= ImGui.IsItemDeactivatedAfterEdit();
        if (ImGui.SliderInt("People in a list", ref config.Rows, MeterFrame.FewestRows, MeterFrame.MostRows))
            config.Rows = Math.Clamp(config.Rows, MeterFrame.FewestRows, MeterFrame.MostRows);
        changed |= ImGui.IsItemDeactivatedAfterEdit();
        if (ImGui.Checkbox("A color for each job", ref config.JobColors))
        {
            Theme.JobColors = config.JobColors;
            changed = true;
        }

        ImGui.Separator();
        picker.Draw();

        ImGui.Separator();
        if (ImGui.Checkbox("Use the numbers from ACT", ref config.UseAct))
        {
            changed = true;
            if (config.UseAct) act.Start(config.ActPort); else act.Dispose();
        }
        if (config.UseAct)
        {
            ImGui.SetNextItemWidth(90 * ImGui.GetIO().FontGlobalScale);
            var port = config.ActPort;
            if (ImGui.InputInt("ACT port", ref port, 0, 0, default, ImGuiInputTextFlags.EnterReturnsTrue) && port is >= 1 and <= 65535)
            {
                config.ActPort = port;
                changed = true;
                act.Start(port);
            }
            ImGui.TextWrapped(act.HasData ? "Connected to ACT."
                : act.Connected ? "Connected to ACT. Waiting for its first fight."
                : "Not connected. In ACT, open Plugins, then OverlayPlugin WSServer, and press Start.");
        }
        if (!act.HasData)
            ImGui.TextWrapped(data.HasTicks
                ? "Counting by itself. The numbers are approximate: shared damage over time is split evenly, and shields are not counted."
                : "Counting by itself, without damage and healing over time.");
        if (changed) config.Save();

        ImGui.Separator();
        ImGui.TextWrapped("Click a list's title to pick what it shows: damage done, healing done, damage taken, overhealing or deaths, for this fight or all fights. Hold the mouse over a name for the details.");
        if (ImGui.SmallButton("Clear both lists"))
        {
            data.Reset();
            act.Reset();
        }
        foreach (var f in frames)
            if (f.Failed && f.LastError != null)
            {
                ImGui.TextWrapped($"{f.Label} stopped. Please report this:");
                ImGui.TextWrapped(f.LastError);
            }
    }
}
