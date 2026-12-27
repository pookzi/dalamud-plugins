using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace DesignDyes;

public sealed unsafe class DesignDyesWindow : Window
{
    private const int RowsPerPage = 16;
    private const ImGuiWindowFlags Fixed = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking |
                                           ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoSavedSettings;
    private static readonly Vector4 Pink = new(1f, 0.45f, 0.72f, 1f);

    private readonly Configuration config;
    private readonly GlamourerFinder finder;

    private GlamourerLink link = null!;
    private object? design;
    private DyeSlot slot = DyeSlot.All[3];
    private int material = -1;
    private int page, layer;

    private Dictionary<uint, SavedRow> rows = new();
    private DateTime rowsRead;

    private (object? Design, DyeSlot Slot, Gear Gear, bool Set, bool Worn, bool GPose) loadedFor;
    private List<GearMaterial> loaded = new();
    private DateTime loadedAt;
    private Gear gear;
    private readonly HashSet<DyeSlot> set = new();
    private bool worn;
    private string problem = string.Empty;

    public DesignDyesWindow(Configuration config, GlamourerFinder finder) : base("###design_dyes_panel", Fixed)
    {
        this.config = config;
        this.finder = finder;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        AllowPinning = false;
        AllowClickthrough = false;
    }

    /// <summary>The same panel is also a module of the Pookzi suite. Whoever has both sees it once.</summary>
    private static bool SuiteHasPanel
    {
        get
        {
            var window = ImGuiP.FindWindowByName("###pookzi_design_dyes");
            return !window.IsNull && (window.Handle->Active != 0 || window.Handle->WasActive != 0);
        }
    }

    private static ImGuiWindowPtr Glamourer => ImGuiP.FindWindowByName("###GlamourerMainWindow");

    public override bool DrawConditions()
    {
        finder.Update();
        if (finder.Link is not { } l || SuiteHasPanel) return Forget();
        var window = Glamourer;
        if (window.IsNull || (window.Handle->Active == 0 && window.Handle->WasActive == 0) || window.Handle->Collapsed != 0) return Forget();
        try
        {
            if (!l.DesignsTabOpen || l.SelectedDesign() is not { } selected) return Forget();
            if (!ReferenceEquals(selected, design) || !ReferenceEquals(link, l))
            {
                design = selected;
                link = l;
                rowsRead = default;
                material = -1;
                page = 0;
                problem = string.Empty;
                if (!l.Sets(design, slot)) slot = DyeSlot.All.FirstOrDefault(s => l.Sets(design, s)) ?? slot;
            }
            return true;
        }
        catch (Exception ex)
        {
            Report(ex);
            return Forget();
        }
    }

    /// <summary>Lets go of Glamourer's design, so a reload of Glamourer isn't kept alive by this window.</summary>
    private bool Forget()
    {
        design = null;
        link = null!;
        loadedFor = default;
        return false;
    }

    public override void PreDraw()
    {
        var g = Glamourer.Handle;
        var scale = ImGuiHelpers.GlobalScale;
        var gap = ImGui.GetStyle().WindowPadding.X;
        var size = config.Open
            ? new Vector2(PanelWidth(), Math.Max(g->Size.Y, 20 * ImGui.GetFrameHeightWithSpacing() + 90 * scale))
            : new Vector2(ImGui.GetFrameHeight() + 2 * gap);
        var x = g->Pos.X + g->Size.X + gap;
        var screen = ImGui.GetMainViewport();
        var left = g->Pos.X - gap - size.X;
        if (x + size.X > screen.Pos.X + screen.Size.X && left >= screen.Pos.X) x = left;
        ImGui.SetNextWindowPos(new Vector2(x, g->Pos.Y));
        ImGui.SetNextWindowSize(size);
    }

    private static float SlotWidth => 112 * ImGuiHelpers.GlobalScale;
    private static float DragsWidth => 200 * ImGuiHelpers.GlobalScale;

    private static float PanelWidth()
    {
        var style = ImGui.GetStyle();
        return SlotWidth + 58 * ImGuiHelpers.GlobalScale + 7 * ImGui.GetFrameHeight() + DragsWidth +
               9 * style.ItemInnerSpacing.X + 3 * style.ItemSpacing.X + 2 * style.WindowPadding.X + style.ScrollbarSize;
    }

    public override void Draw()
    {
        if (design == null) return;
        if (!config.Open)
        {
            if (IconButton("open", FontAwesomeIcon.Palette, "Color the advanced dyes of this design")) SetOpen(true);
            return;
        }

        try
        {
            Load();
            DrawHeader();
            using (var list = ImRaii.Child("##slots", new Vector2(SlotWidth, 0)))
                if (list.Success) DrawSlots();
            ImGui.SameLine();
            using var body = ImRaii.Child("##colors", Vector2.Zero);
            if (body.Success) DrawGear();
        }
        catch (Exception ex) { Report(ex); }
    }

    private void SetOpen(bool open)
    {
        config.Open = open;
        config.Save();
    }

    private void Report(Exception ex)
    {
        var inner = (ex as TargetInvocationException)?.InnerException ?? ex;
        if (problem == inner.Message) return;
        problem = inner.Message;
        Svc.Log.Error(ex, "[dyes]");
    }

    // ---- what is shown

    private void Load()
    {
        var now = DateTime.UtcNow;
        if (now > rowsRead.AddMilliseconds(250))
        {
            rows = link.RowsOf(design!);
            rowsRead = now;

            var me = GearMaterials.Me();
            set.Clear();
            foreach (var s in DyeSlot.All)
                if (link.Sets(design!, s)) set.Add(s);
            // Only what this design sets itself. What is worn in the other slots belongs to another design.
            gear = link.GearOf(design!, slot);
            worn = set.Contains(slot) && GearMaterials.Wears(me, slot, gear);

            var key = (design, slot, gear, set.Contains(slot), worn, Svc.ClientState.IsGPosing);
            // On the character the mods can change at any moment; files are only read again when something changed.
            if (key != loadedFor || worn && now > loadedAt.AddSeconds(1))
            {
                loaded = !set.Contains(slot) ? new List<GearMaterial>() : worn ? GearMaterials.FromCharacter(me, slot, gear.Stain1, gear.Stain2) : new List<GearMaterial>();
                if (loaded.Count == 0 && set.Contains(slot)) loaded = GearMaterials.FromFiles(slot, gear, GearMaterials.BodyCode(me), link);
                loadedFor = key;
                loadedAt = now;
            }
        }
        if (loaded.All(m => m.Index != material)) material = loaded.Count > 0 ? loaded[0].Index : -1;
    }

    private void DrawHeader()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Pink, "Advanced dyes");
        ImGui.SameLine();
        var button = ImGui.GetFrameHeight();
        var gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var buttons = ImGui.GetWindowContentRegionMax().X - 2 * button - gap;
        var name = link.NameOf(design!);
        var at = ImGui.GetCursorScreenPos();
        ImGui.PushClipRect(at, at + new Vector2(buttons - ImGui.GetCursorPosX() - gap, button), true);
        ImGui.TextUnformatted($"in {name}");
        ImGui.PopClipRect();
        Tip($"Colors go into the design \"{name}\", the one that is open in Glamourer. Your other designs stay as they are.");
        ImGui.SameLine(buttons);
        if (IconButton("again", FontAwesomeIcon.Sync, "Read the gear's own colors again, after you changed a mod"))
        {
            loadedFor = default;
            rowsRead = default;
        }
        ImGui.SameLine(0, gap);
        if (IconButton("close", FontAwesomeIcon.Times, "Fold this panel away")) SetOpen(false);

        if (ImGui.Checkbox("Show on my character", ref config.ShowOnMe)) config.Save();
        Tip("While you wear a piece of this design, you see its new colors on you right away.");
        ImGui.Separator();
    }

    private void DrawSlots()
    {
        foreach (var s in DyeSlot.All)
        {
            var has = rows.Keys.Any(s.Owns);
            var sets = set.Contains(s);
            using var color = ImRaii.PushColor(ImGuiCol.Text, has ? Pink : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled], has || !sets);
            if (ImGui.Selectable(s.Label, s == slot, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetFrameHeight())) && s != slot)
            {
                slot = s;
                problem = string.Empty;
                material = -1;
                page = 0;
                rowsRead = default;
                Load();
            }
            color.Pop();
            if (has) Tip(sets ? "This design has advanced dyes here." : "This design has advanced dyes here, but doesn't set this slot itself.");
            else if (!sets) Tip("This design doesn't set this slot.");
        }
    }

    private void DrawGear()
    {
        if (problem.Length > 0)
        {
            ImGui.TextWrapped("Something went wrong. Please report this:");
            ImGui.TextWrapped(problem);
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(gear.Name.Length > 0 && set.Contains(slot) ? $"{slot.Label}: {gear.Name}" : slot.Label);
        if (!set.Contains(slot))
        {
            DrawNotSet();
            return;
        }

        if (loaded.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextWrapped(slot.IsBody || gear.Set != 0
                ? "No colors to change were found here. If this is a mod, switch it on in Penumbra or put the design on, then press the round arrow at the top."
                : "There is nothing in this slot.");
            return;
        }

        var locked = link.Locked(design!);
        if (locked) ImGui.TextColored(Pink, "This design is locked in Glamourer.");

        using (var bar = ImRaii.TabBar("##materials"))
            if (bar.Success)
                foreach (var m in loaded)
                {
                    var has = rows.Keys.Any(k => slot.Owns(k) && (k >> 8 & 0xFF) == m.Index);
                    using var color = ImRaii.PushColor(ImGuiCol.Text, Pink, has);
                    using var item = ImRaii.TabItem($"Mat {(char)('A' + m.Index)}###{slot.Label}{m.Index}");
                    color.Pop();
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(m.Path);
                    if (item.Success) material = m.Index;
                }

        if (loaded.Find(m => m.Index == material) is not { } shown) return;
        DrawPages(shown.Dawntrail);
        using var disabled = ImRaii.Disabled(locked);
        for (var i = 0; i < RowsPerPage; i++) DrawRow(shown, page * RowsPerPage + i);
        ImGui.Separator();
        DrawTable(shown);
    }

    private void DrawNotSet()
    {
        ImGui.Spacing();
        ImGui.TextWrapped("This design doesn't set this slot, so there is nothing of it to color here. Open the design that has the piece, or switch the slot on in this design.");
        var saved = rows.Keys.Where(slot.Owns).ToList();
        if (saved.Count == 0) return;

        ImGui.Spacing();
        ImGui.TextWrapped($"It does have {saved.Count} color row{(saved.Count == 1 ? "" : "s")} saved here. If this design is above your clothing design in Automation, these win over the colors in that one.");
        using (ImRaii.Disabled(link.Locked(design!)))
            if (ImGui.Button("Take them out of this design") && ImGui.GetIO().KeyCtrl)
            {
                foreach (var key in saved) link.RemoveRow(design!, key);
                rowsRead = default;
            }
        Tip("Hold Ctrl and click. Only the colors of this slot go, the rest of the design stays.");
    }

    private void DrawPages(bool dawntrail)
    {
        void Choice(string label, bool on, Action pick)
        {
            using var color = ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(on ? ImGuiCol.TabActive : ImGuiCol.Tab));
            if (ImGui.Button(label)) pick();
            ImGui.SameLine(0, 1);
        }

        Choice("Rows 1-8", page == 0, () => page = 0);
        Choice("Rows 9-16", page == 1, () => page = 1);
        if (dawntrail)
        {
            ImGui.SameLine(0, ImGui.GetStyle().ItemSpacing.X * 2);
            Choice("Base", layer == 0, () => layer = 0);
            Choice("Sheen", layer == 1, () => layer = 1);
            Choice("Extra", layer == 2, () => layer = 2);
        }
        ImGui.NewLine();
    }

    // ---- one row

    private DyeRow Current(GearMaterial m, int row, out SavedRow saved, out bool has)
    {
        var game = DyeRow.From(m.Table, row, m.Dawntrail);
        has = rows.TryGetValue(slot.Key(m.Index, row), out saved);
        return has && !saved.Revert ? saved.Value.Over(game) : game;
    }

    private void DrawRow(GearMaterial m, int row)
    {
        using var id = ImRaii.PushId(row);
        var value = Current(m, row, out var saved, out var has);
        var gap = ImGui.GetStyle().ItemInnerSpacing.X;

        HighlightButton(m, (byte)row, "Blink this row on your character");
        ImGui.SameLine(0, gap);
        ImGui.AlignTextToFramePadding();
        var start = ImGui.GetCursorPosX();
        using (ImRaii.PushColor(ImGuiCol.Text, Pink, has))
        using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled), has && !saved.Enabled))
            ImGui.TextUnformatted($"Row {row / 2 + 1}{(row % 2 == 0 ? 'A' : 'B')}");
        if (has)
            Tip(!saved.Enabled ? "Saved in the design but switched off. Changing it switches it on."
                : saved.Revert ? "The design puts this row back to the gear's own colors. Changing it replaces that."
                : "This row is saved in the design.");

        ImGui.SameLine(start + 58 * ImGuiHelpers.GlobalScale);
        var changed = Swatch("Color (diffuse)", "D", ref value.Diffuse);
        ImGui.SameLine(0, gap);
        changed |= Swatch("Shine color (specular)", "S", ref value.Specular);
        ImGui.SameLine(0, gap);
        changed |= Swatch("Glow color (emissive)", "E", ref value.Emissive);
        ImGui.SameLine(0, gap);
        changed |= Drags(m.Dawntrail, ref value, gap);

        ImGui.SameLine(0, gap);
        if (IconButton("copy", FontAwesomeIcon.Copy, "Copy this row. You can paste it on your character in Glamourer too."))
            link.Clipboard = (value, m.Dawntrail);
        ImGui.SameLine(0, gap);
        var clipboard = link.Clipboard;
        using (ImRaii.Disabled(clipboard == null))
            if (IconButton("paste", FontAwesomeIcon.Paste, "Paste a copied row here") && clipboard is { } c)
            {
                value = c.Row.Over(value);
                changed = true;
            }
        ImGui.SameLine(0, gap);
        using (ImRaii.Disabled(!has))
            if (IconButton("undo", FontAwesomeIcon.Undo, "Take this row out of the design, back to the gear's own colors"))
            {
                Remove(m, row);
                rowsRead = default;
                return;
            }

        if (changed) Save(m, row, value);
    }

    private static bool Swatch(string name, string letter, ref Vector3 color)
    {
        var flags = ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop;
        if (color.X > 1 || color.Y > 1 || color.Z > 1) flags |= ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float;
        var changed = ImGui.ColorEdit3($"{name}##{letter}", ref color, flags);
        Tip(name);

        var min = ImGui.GetItemRectMin();
        var size = ImGui.GetItemRectSize();
        var bright = color.X * 0.3f + color.Y * 0.59f + color.Z * 0.11f > 0.5f;
        ImGui.GetWindowDrawList().AddText(min + (size - ImGui.CalcTextSize(letter)) / 2, bright ? 0xFF000000 : 0xFFFFFFFF, letter);
        return changed;
    }

    private bool Drags(bool dawntrail, ref DyeRow v, float gap)
    {
        const float max = 65504f;
        const float tiny = 0.000001f;
        bool changed;
        if (!dawntrail)
        {
            changed = Drag("gloss", "Gloss", ref v.GlossStrength, 1, "%.1f G", 0, max, Math.Max(0.01f, 0.005f * v.GlossStrength), 2, gap);
            ImGui.SameLine(0, gap);
            return changed | Drag("strength", "Shine strength", ref v.SpecularStrength, 100, "%.0f%% SS", 0, max, 0.5f, 2, gap);
        }
        switch (layer)
        {
            case 0:
                changed = Drag("rough", "Roughness", ref v.Roughness, 100, "%.0f%% Rg", 0, 1, 0.25f, 2, gap);
                ImGui.SameLine(0, gap);
                return changed | Drag("metal", "Metalness", ref v.Metalness, 100, "%.0f%% Mt", 0, 1, 0.25f, 2, gap);
            case 1:
                changed = Drag("sheen", "Sheen", ref v.Sheen, 100, "%.0f%% Sh", 0, max, 0.25f, 3, gap);
                ImGui.SameLine(0, gap);
                changed |= Drag("tint", "Sheen tint", ref v.SheenTint, 100, "%.0f%% ST", -max, max, 0.25f, 3, gap);
                ImGui.SameLine(0, gap);
                var roughness = 1 / Math.Max(v.SheenAperture, tiny);
                if (!Drag("aperture", "Sheen roughness", ref roughness, 100, "%.0f%% SR", 1 / max, max, 0.25f, 3, gap)) return changed;
                v.SheenAperture = Math.Clamp(1 / roughness, tiny, max);
                return true;
            default:
                // Shown in camera stops, like Glamourer does; 0 is completely dark.
                var stops = v.Exposure <= 0 ? -8.1f : MathF.Log2(v.Exposure) * 0.5f;
                changed = false;
                if (Drag("exposure", "Exposure", ref stops, 1, "%.1f X", -8.1f, 7.99f, 0.025f, 4, gap))
                {
                    v.Exposure = stops < -8f ? 0 : MathF.Pow(2, stops * 2);
                    changed = true;
                }
                ImGui.SameLine(0, gap);
                changed |= Drag("aniso", "Anisotropy (only does something on A rows)", ref v.Anisotropy, 1, "%.1f A", 0, max, 0.025f, 4, gap);
                ImGui.SameLine(0, gap);
                float sphere = v.SphereMapIndex;
                if (Drag("sphere", "Sphere map number", ref sphere, 1, "%.0f #", 0, 255, 0.1f, 4, gap))
                {
                    v.SphereMapIndex = (ushort)MathF.Round(sphere);
                    changed = true;
                }
                ImGui.SameLine(0, gap);
                return changed | Drag("mask", "Sphere map strength", ref v.SphereMapMask, 100, "%.0f%% S", 0, max, 0.25f, 4, gap);
        }
    }

    /// <param name="times">What the number is multiplied with on screen, 100 for percent.</param>
    /// <param name="across">How many of these boxes share the width.</param>
    private static bool Drag(string id, string name, ref float value, float times, string format, float min, float max, float speed, int across, float gap)
    {
        ImGui.SetNextItemWidth(MathF.Floor((DragsWidth + gap - (across - 1) * gap) / across));
        var shown = value * times;
        var changed = ImGui.DragFloat($"##{id}", ref shown, speed, min * times, max * times, format, ImGuiSliderFlags.AlwaysClamp);
        Tip(name);
        if (changed) value = Math.Clamp(shown / times, min, max);
        return changed;
    }

    // ---- the whole material

    private void DrawTable(GearMaterial m)
    {
        var gap = ImGui.GetStyle().ItemInnerSpacing.X;
        HighlightButton(m, byte.MaxValue, "Blink this whole material on your character");
        ImGui.SameLine(0, gap);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("All rows of this material");

        ImGui.SameLine(ImGui.GetContentRegionMax().X - 3 * ImGui.GetFrameHeight() - 2 * gap);
        if (IconButton("copy", FontAwesomeIcon.Copy, "Copy all rows. You can paste them on your character in Glamourer too."))
        {
            var table = (Half[])m.Table.Clone();
            for (var i = 0; i < DyeRow.Rows; i++) Current(m, i, out _, out _).Apply(table, i, m.Dawntrail);
            ImGui.SetClipboardText(Convert.ToBase64String(MemoryMarshal.AsBytes<Half>(table)));
        }
        ImGui.SameLine(0, gap);
        if (IconButton("paste", FontAwesomeIcon.Paste, "Hold Ctrl and click to paste copied rows over all rows of this material") && ImGui.GetIO().KeyCtrl)
        {
            var bytes = new byte[DyeRow.TableBytes + 64];
            if (Convert.TryFromBase64String((ImGui.GetClipboardText() ?? string.Empty).Trim(), bytes, out var length) && length == DyeRow.TableBytes)
            {
                var table = MemoryMarshal.Cast<byte, Half>(bytes.AsSpan(0, DyeRow.TableBytes));
                for (var i = 0; i < DyeRow.Rows; i++) Save(m, i, DyeRow.From(table, i, m.Dawntrail));
            }
        }
        ImGui.SameLine(0, gap);
        if (IconButton("undo", FontAwesomeIcon.Undo, "Hold Ctrl and click to take all rows of this material out of the design") && ImGui.GetIO().KeyCtrl)
        {
            for (var i = 0; i < DyeRow.Rows; i++)
                if (rows.ContainsKey(slot.Key(m.Index, i))) Remove(m, i);
            rowsRead = default;
        }
    }

    // ---- saving

    private void Save(GearMaterial m, int row, in DyeRow value)
    {
        var key = slot.Key(m.Index, row);
        link.SetRow(design!, key, value, m.Dawntrail, rows.TryGetValue(key, out var before) && before.Revert);
        rows[key] = new SavedRow(value, true, false, m.Dawntrail);
        ShowOnMe(m, row, value);
    }

    private void Remove(GearMaterial m, int row)
    {
        link.RemoveRow(design!, slot.Key(m.Index, row));
        ShowOnMe(m, row, null);
    }

    private void ShowOnMe(GearMaterial m, int row, DyeRow? value)
    {
        if (!config.ShowOnMe || !worn) return;
        var me = GearMaterials.Me();
        if (me == null || !GearMaterials.Wears(me, slot, gear) || GearMaterials.GameTable(me, slot, m.Index) is not { } game) return;
        link.Show((nint)me, slot, slot.Key(m.Index, row), DyeRow.From(game, row, m.Dawntrail), value);
    }

    private void HighlightButton(GearMaterial m, byte row, string tip)
    {
        using (ImRaii.Disabled(!worn)) IconButton("blink", FontAwesomeIcon.Crosshairs, string.Empty);
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return;
        ImGui.SetTooltip(worn ? tip : "Put the design on to see on your character which part this is.");
        var me = GearMaterials.Me();
        if (worn && me != null)
            link.Highlight(slot.Key(m.Index, row), me->ObjectIndex, GearMaterials.LiveTexture(me, slot, m.Index));
    }

    // ---- small things

    private static bool IconButton(string id, FontAwesomeIcon icon, string tip)
    {
        bool clicked;
        using (Svc.PluginInterface.UiBuilder.IconFontHandle.Push())
            clicked = ImGui.Button($"{icon.ToIconString()}##{id}", new Vector2(ImGui.GetFrameHeight()));
        if (tip.Length > 0) Tip(tip);
        return clicked;
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(text);
    }
}
