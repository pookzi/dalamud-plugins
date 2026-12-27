using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;

namespace PookziMeter;

/// <summary>The part of the settings where users pick a font and a bar texture from their own WoW addons.</summary>
internal sealed class StylePicker
{
    private readonly Configuration config;
    private readonly OwnStyle style;
    private readonly FileDialogManager files = new();
    private Task<WowFolder.Found>? search;
    private string filter = "";
    private bool guessed;

    /// <summary>Shows the lists with made-up names, to see what a font or texture looks like.</summary>
    public bool Trying { get => config.Trying; set => config.Trying = value; }

    public StylePicker(Configuration config, OwnStyle style)
    {
        this.config = config;
        this.style = style;
    }

    public void Draw()
    {
        files.Draw();
        if (!ImGui.CollapsingHeader("Use the look of your own WoW")) return;
        if (!guessed)
        {
            guessed = true;
            if (config.WowFolder.Length == 0) config.WowFolder = WowFolder.Guess();
        }

        ImGui.TextWrapped("Pick a font and a bar texture from your WoW addons. The files stay on your computer and are only read.");
        ImGui.TextUnformatted("WoW folder: " + (config.WowFolder.Length > 0 ? config.WowFolder : "not found"));
        if (ImGui.Button("Choose folder"))
            files.OpenFolderDialog("Choose your World of Warcraft folder", (ok, path) =>
            {
                if (!ok) return;
                config.WowFolder = path;
                config.Save();
                Search();
            }, config.WowFolder.Length > 0 ? config.WowFolder : null, true);
        ImGui.SameLine();
        ImGui.BeginDisabled(config.WowFolder.Length == 0 || search is { IsCompleted: false });
        if (ImGui.Button("Look for fonts and textures"))
        {
            config.Save();
            Search();
        }
        ImGui.EndDisabled();

        var found = search is { IsCompletedSuccessfully: true } ? search.Result : null;
        if (search is { IsCompleted: false }) ImGui.TextDisabled("Looking...");
        else if (search?.Exception is { } ex) ImGui.TextWrapped("That didn't work: " + ex.GetBaseException().Message);
        else if (found != null) ImGui.TextDisabled($"Found {found.Fonts.Count} fonts and {found.Bars.Count} bar textures.");

        Pick("Font", found?.Fonts, false, ref config.FontFile, "Fonts{.ttf,.otf}", style.FontProblem);
        Pick("Bar texture", found?.Bars, true, ref config.BarFile, "Bar textures{.tga,.blp,.png}", style.BarProblem);
        ImGui.Checkbox("Show the lists with made-up names", ref config.Trying);
        ImGui.TextDisabled("WoW's own fonts and textures are packed inside the game, so only those of addons show up.");
    }

    private void Search()
    {
        var folder = config.WowFolder;
        search = Task.Run(() => WowFolder.Search(folder));
    }

    private void Pick(string label, List<WowFolder.Item>? items, bool pictures, ref string chosen, string kinds, string? problem)
    {
        ImGui.PushID(label);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.5f);
        if (ImGui.BeginCombo(label, chosen.Length == 0 ? "Built in" : Path.GetFileNameWithoutExtension(chosen), ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.IsWindowAppearing()) filter = "";
            if (ImGui.Selectable("Built in", chosen.Length == 0)) Choose(ref chosen, "");
            if (items == null) ImGui.TextDisabled("Press \"Look for fonts and textures\" first.");
            else
            {
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##filter", "Search", ref filter, 64);
                foreach (var item in items)
                {
                    if (filter.Length > 0 && !item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) && !item.Addon.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                    Line(item, pictures, ref chosen);
                }
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("File..."))
            files.OpenFileDialog("Choose a file", kinds, (ok, paths) =>
            {
                if (!ok || paths.Count == 0) return;
                if (pictures) config.BarFile = paths[0]; else config.FontFile = paths[0];
                config.Save();
            }, 1, config.WowFolder.Length > 0 ? config.WowFolder : null, true);
        if (problem != null) ImGui.TextWrapped(problem);
        ImGui.PopID();
    }

    private void Line(WowFolder.Item item, bool pictures, ref string chosen)
    {
        ImGui.PushID(item.Path);
        var at = ImGui.GetCursorScreenPos();
        var height = ImGui.GetTextLineHeight();
        var wide = pictures ? height * 7f : 0f;
        if (ImGui.Selectable("##pick", chosen == item.Path)) Choose(ref chosen, item.Path);
        if (ImGui.IsItemVisible())
        {
            var dl = ImGui.GetWindowDrawList();
            if (pictures && style.Sample(item.Path) is { } picture)
                dl.AddImage(picture.Handle, at, at + new Vector2(wide - 8f, height), Vector2.Zero, Vector2.One, Theme.Col(Theme.JobColor(25)));
            dl.AddText(at + new Vector2(wide, 0f), ImGui.GetColorU32(ImGuiCol.Text), item.Name);
            dl.AddText(at + new Vector2(wide + ImGui.CalcTextSize(item.Name + "  ").X, 0f), ImGui.GetColorU32(ImGuiCol.TextDisabled), item.Addon);
        }
        ImGui.PopID();
    }

    private void Choose(ref string chosen, string path)
    {
        chosen = path;
        config.Save();
    }
}
