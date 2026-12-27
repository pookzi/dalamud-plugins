using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PookziMenu;

/// <summary>A list of what this character has, to click things into the menu.</summary>
internal sealed class PickerWindow : Window
{
    private readonly Menu menu;
    private Group group;
    private List<Choice> choices = new();
    private readonly List<Choice> found = new();
    private string search = "";
    private long nextRead;

    public PickerWindow(Menu menu) : base("Add to the menu###pookzi_menu_picker")
    {
        this.menu = menu;
        Size = new Vector2(380, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Show(Group wanted)
    {
        Pick(wanted);
        IsOpen = true;
        BringToFront();
    }

    private void Pick(Group wanted)
    {
        group = wanted;
        search = "";
        nextRead = 0;
    }

    public override void Draw()
    {
        for (var i = 0; i < Names.Groups.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            if (ImGui.RadioButton(Names.Groups[i], (int)group == i)) Pick((Group)i);
        }
        ImGui.SetNextItemWidth(-1);
        var changed = ImGui.InputTextWithHint("##search", "Search", ref search, 60);
        if (Environment.TickCount64 >= nextRead)
        {
            nextRead = Environment.TickCount64 + 3000;
            choices = Catalog.For(group);
            changed = true;
        }
        if (changed)
        {
            found.Clear();
            var text = search.Trim();
            foreach (var c in choices)
                if (c.Search.Contains(text, StringComparison.CurrentCultureIgnoreCase)) found.Add(c);
        }

        if (ImGui.BeginChild("##choices")) Rows();
        ImGui.EndChild();
    }

    private void Rows()
    {
        if (found.Count == 0) ImGui.TextDisabled(search.Trim().Length > 0 ? "Nothing with that name" : "Nothing to add here");
        var height = ImGui.GetFrameHeight();
        var section = "";
        (Choice Choice, bool In)? clicked = null;
        foreach (var c in found)
        {
            if (c.Section != section)
            {
                section = c.Section;
                ImGui.TextDisabled(section);
            }
            // Mounts and emotes can be hundreds of rows.
            if (!ImGui.IsRectVisible(new Vector2(1, height)))
            {
                ImGui.Dummy(new Vector2(1, height));
                continue;
            }
            var isIn = menu.Contains(group, c.Type, c.Id);
            var at = ImGui.GetCursorScreenPos();
            if (ImGui.Selectable($"##{c.Type}{c.Id}", isIn, ImGuiSelectableFlags.None, new Vector2(0, height))) clicked = (c, isIn);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(isIn ? "Click to take it out" : "Click to add it");
            var dl = ImGui.GetWindowDrawList();
            Theme.Icon(dl, c.Icon, at, at + new Vector2(height), Theme.Col(Theme.White));
            dl.AddText(at + new Vector2(height + 8, (height - ImGui.GetTextLineHeight()) * 0.5f), ImGui.GetColorU32(ImGuiCol.Text), c.Name);
            if (isIn)
            {
                const string mark = "in the menu";
                var x = at.X + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(mark).X;
                dl.AddText(new Vector2(x, at.Y + (height - ImGui.GetTextLineHeight()) * 0.5f), Theme.Col(Theme.Gold), mark);
            }
        }
        if (clicked is not { } it) return;
        if (it.In) menu.Remove(group, it.Choice.Type, it.Choice.Id);
        else menu.Add(group, it.Choice.Type, it.Choice.Id);
    }
}
