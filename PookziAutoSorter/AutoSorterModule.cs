using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using PookziAutoSorter.Suite;

namespace PookziAutoSorter.AutoSorter;

/// <summary>Sorts all mods in Penumbra into folders by what they change, and gives the folders colors.</summary>
public sealed class AutoSorterModule : Module<AutoSorterConfig>
{
    private const int KeepRecent = 15;
    /// <summary>With a few at a time, the game goes on while hundreds of mods are moved.</summary>
    private const int MovesPerFrame = 10;
    private static readonly Vector4 Red = new(1f, 0.4f, 0.3f, 1f);

    /// <summary>A mod that isn't in the folder for its kind.</summary>
    private sealed class Plan
    {
        public required string Mod;
        public required string From;
        public required SortKind Kind;
        public required string Folder;
        public bool Wanted = true;
    }

    private sealed record Look(List<Plan> Plans, int Right, List<string> Unknown);

    public override string Id => "mods";
    public override string Name => "Penumbra Auto-Sorter";
    public override string Description =>
        "Sorts your Penumbra mods into folders by what they change: hair, outfits, animations and so on, each with its own color. "
        + "New mods go to the right folder as soon as you import them, and it can sort all the mods you already have.";
    public override FontAwesomeIcon Icon => FontAwesomeIcon.Palette;

    private readonly PenumbraList penumbra = new();
    private readonly ConcurrentQueue<(string Mod, DateTime Due)> imported = new();
    private readonly Queue<Action> moves = new();
    private Task<(string Mod, SortKind? Kind)>? reading;
    private Task<Look>? looking;
    private Look? look;
    private DateTime? paintAt;
    private bool pickedColor;
    private List<(string Path, Vector3? Color)> allFolders = new();
    private DateTime readFoldersAt;
    private string foldersProblem = string.Empty;
    private string search = string.Empty;
    /// <summary>Folders that lost their own color and still have to be told.</summary>
    private readonly HashSet<string> cleared = new(StringComparer.OrdinalIgnoreCase);
    private string problem = string.Empty;
    private string note = string.Empty;

    protected override void OnEnable()
    {
        if (Config.AddMissingFolders()) SaveConfig();
        penumbra.OnAdded(OnImported);
        Svc.Framework.Update += OnUpdate;
    }

    protected override void OnDisable()
    {
        Svc.Framework.Update -= OnUpdate;
        penumbra.StopOnAdded(OnImported);
        imported.Clear();
        // What was moved so far can still be put back later.
        if (moves.Count > 0 || pickedColor) SaveConfig();
        moves.Clear();
        look = null;
    }

    /// <summary>Penumbra is still busy with the mod at this moment, so it waits a second.</summary>
    private void OnImported(string mod)
    {
        if (Config.SortNewMods) imported.Enqueue((mod, DateTime.UtcNow.AddSeconds(1)));
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            if (reading is { IsCompleted: true } done)
            {
                reading = null;
                var (mod, kind) = done.GetAwaiter().GetResult();
                if (kind is { } k && FolderFor(k) is { } folder) SortImported(mod, folder);
            }
            if (reading == null && imported.TryPeek(out var next) && DateTime.UtcNow >= next.Due && imported.TryDequeue(out next))
            {
                var root = penumbra.Root();
                reading = Task.Run(() =>
                {
                    var folder = Path.Combine(root, next.Mod);
                    return (next.Mod, ModContents.Read(folder));
                });
            }
            if (looking is { IsCompleted: true } looked)
            {
                looking = null;
                look = looked.GetAwaiter().GetResult();
            }
            for (var i = 0; i < MovesPerFrame && moves.TryDequeue(out var move); i++)
            {
                move();
                // Now and then too, so that everything can be put back even when the game closes halfway.
                if (moves.Count % 100 == 0) SaveConfig();
                if (moves.Count > 0) continue;
                PaintSoon();
            }
            if (paintAt <= DateTime.UtcNow)
            {
                paintAt = null;
                if (pickedColor) SaveConfig();
                pickedColor = false;
                if (Config.ColorFolders) Paint(true);
            }
        }
        catch (Exception ex) { Report(ex); }
    }

    private void Report(Exception ex)
    {
        problem = ex.InnerException?.Message ?? ex.Message;
        Svc.Log.Error(ex, "[mods] Could not sort");
    }

    // ---- Folders ----

    private static string Clean(string folder) => string.Join('/', folder.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private string FullFolder(string folder) => Clean($"{Config.MainFolder}/{folder}");

    /// <summary>Null when this kind stays where it is.</summary>
    private string? FolderFor(SortKind kind) =>
        Config.Folders.Find(f => f.Kind == kind) is { } found && Clean(found.Folder).Length > 0 ? FullFolder(found.Folder) : null;

    private static string FolderOf(string path) => path.LastIndexOf('/') is var at and >= 0 ? path[..at] : string.Empty;

    private void SortImported(string mod, string folder)
    {
        if (Move(mod, folder) is not { } moved) return;
        Config.Recent.Insert(0, moved);
        if (Config.Recent.Count > KeepRecent) Config.Recent.RemoveRange(KeepRecent, Config.Recent.Count - KeepRecent);
        SaveConfig();
        PaintSoon();
        if (Config.TellInChat) Svc.Chat.Print($"[Auto-Sorter] {mod} is in {folder}.");
    }

    /// <summary>Returns null when the mod is there already, or when it couldn't be moved.</summary>
    private MovedMod? Move(string mod, string folder)
    {
        if (penumbra.PathOf(mod) is not { } from || FolderPainter.IsIn(FolderOf(from), folder)) return null;
        if (penumbra.MoveTo(mod, folder) is { } to) return new MovedMod { Mod = mod, From = from, To = to };
        problem = $"Penumbra didn't let me move {mod} to {folder}.";
        return null;
    }

    /// <summary>A moment later, so that picking a color doesn't change the list with every step of the mouse.</summary>
    private void PaintSoon() => paintAt = DateTime.UtcNow.AddSeconds(0.5);

    private void Paint(bool on)
    {
        var colors = new Dictionary<string, Vector4?>(StringComparer.OrdinalIgnoreCase);
        // Two kinds can share a folder. The first one in the list decides about its color.
        foreach (var kind in Config.Folders)
            if (FolderFor(kind.Kind) is { } folder)
                colors.TryAdd(folder, on ? new Vector4(kind.Color, 1f) : null);
        foreach (var own in Config.OwnColors) colors.TryAdd(own.Folder, on ? new Vector4(own.Color, 1f) : null);
        // Inside a folder with a color they take that one, all others get Penumbra's own again.
        foreach (var folder in cleared)
            if (!colors.Keys.Any(c => FolderPainter.IsIn(folder, c))) colors[folder] = null;
        FolderPainter.Paint(colors);
        cleared.Clear();
        readFoldersAt = default;
    }

    // ---- All mods ----

    private void LookThrough()
    {
        var root = penumbra.Root();
        var folders = Config.Folders.Select(f => (f.Kind, Folder: FolderFor(f.Kind))).Where(f => f.Folder != null).ToDictionary(f => f.Kind, f => f.Folder!);
        var alone = Config.LeaveAlone.Split(',').Select(Clean).Where(f => f.Length > 0).ToList();
        var mods = penumbra.AllMods()
            .Select(m => (Mod: m, Path: penumbra.PathOf(m)))
            .Where(m => m.Path != null && !(Config.OnlyLooseMods && m.Path.Contains('/')) && !alone.Exists(a => FolderPainter.IsIn(FolderOf(m.Path), a)))
            .ToList();
        (note, problem, look) = (string.Empty, string.Empty, null);
        looking = Task.Run(() =>
        {
            var plans = new ConcurrentBag<Plan>();
            var unknown = new ConcurrentBag<string>();
            var right = 0;
            Parallel.ForEach(mods, new ParallelOptions { MaxDegreeOfParallelism = 4 }, mod =>
            {
                try
                {
                    if (ModContents.Read(Path.Combine(root, mod.Mod)) is not { } kind) unknown.Add(mod.Mod);
                    else if (folders.TryGetValue(kind, out var folder) && !FolderPainter.IsIn(FolderOf(mod.Path!), folder))
                        plans.Add(new Plan { Mod = mod.Mod, From = mod.Path!, Kind = kind, Folder = folder });
                    else System.Threading.Interlocked.Increment(ref right);
                }
                catch (Exception ex)
                {
                    unknown.Add(mod.Mod);
                    Svc.Log.Warning(ex, $"[mods] Could not read {mod.Mod}");
                }
            });
            return new Look(plans.OrderBy(p => p.Kind).ThenBy(p => p.Mod).ToList(), right, unknown.Order().ToList());
        });
    }

    private void MovePlans(List<Plan> wanted)
    {
        look = null;
        Config.LastBatch.Clear();
        foreach (var plan in wanted)
            moves.Enqueue(() =>
            {
                if (Move(plan.Mod, plan.Folder) is { } moved) Config.LastBatch.Add(moved);
            });
        moves.Enqueue(() => note = $"Done. {Config.LastBatch.Count} mods were moved.");
    }

    private void UndoBatch()
    {
        look = null;
        var batch = Config.LastBatch;
        Config.LastBatch = new List<MovedMod>();
        var back = 0;
        // The last one first, so that names that had to change are free again.
        foreach (var moved in Enumerable.Reverse(batch))
            moves.Enqueue(() =>
            {
                // Somebody may have moved it since then.
                if (penumbra.PathOf(moved.Mod) != moved.To) return;
                if (penumbra.PutBack(moved.Mod, moved.From) || penumbra.MoveTo(moved.Mod, FolderOf(moved.From)) != null) back++;
            });
        moves.Enqueue(() => note = $"{back} mods are back where they were.");
    }

    // ---- The page ----

    public override void DrawSettings()
    {
        if (problem.Length > 0)
        {
            using var red = ImRaii.PushColor(ImGuiCol.Text, Red);
            ImGui.TextWrapped($"Something went wrong: {problem}");
        }
        try
        {
            if (ImGui.Checkbox("Sort new mods when I import them", ref Config.SortNewMods)) SaveConfig();
            using (ImRaii.Disabled(!Config.SortNewMods))
                if (ImGui.Checkbox("Say in chat where a new mod went", ref Config.TellInChat)) SaveConfig();

            Title("Folders and colors");
            ImGui.TextWrapped("Click a color to pick your own. Your folders in Penumbra change with it.");
            DrawFolders();

            Title("All my folders");
            DrawAllFolders();

            Title("Sort the mods I already have");
            DrawAllMods();

            Title("New mods that were sorted");
            if (Config.Recent.Count == 0) ImGui.TextDisabled("None yet.");
            foreach (var moved in Config.Recent) ImGui.TextWrapped(moved.To);
        }
        catch (Exception ex) { Report(ex); }
    }

    private static void Title(string text)
    {
        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.TextUnformatted(text);
        ImGui.Separator();
    }

    private static string NameOf(SortKind kind) => kind switch
    {
        SortKind.Hair => "Hair",
        SortKind.Face => "Faces, eyes, makeup",
        SortKind.Body => "Bodies, skins, tattoos",
        SortKind.Outfit => "Clothes",
        SortKind.Accessory => "Jewelry, accessories",
        SortKind.Weapon => "Weapons",
        SortKind.Animation => "Emotes, dances, poses, walks",
        SortKind.Ability => "Job skills and effects",
        SortKind.Creature => "Minions, mounts, monsters",
        SortKind.World => "Housing and places",
        SortKind.Interface => "Interface, icons",
        SortKind.Sound => "Music, sounds",
        _ => kind.ToString(),
    };

    private void DrawFolders()
    {
        using (var table = ImRaii.Table("folders", 3, ImGuiTableFlags.SizingStretchProp))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Color", ImGuiTableColumnFlags.WidthFixed);
                ImGui.TableSetupColumn("What it changes", ImGuiTableColumnFlags.WidthStretch, 1);
                ImGui.TableSetupColumn("Folder", ImGuiTableColumnFlags.WidthStretch, 1);
                ImGui.TableHeadersRow();
                foreach (var kind in Config.Folders)
                {
                    using var id = ImRaii.PushId((int)kind.Kind);
                    ImGui.TableNextColumn();
                    if (ImGui.ColorEdit3("##color", ref kind.Color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.PickerHueWheel | ImGuiColorEditFlags.NoTooltip))
                        (pickedColor, paintAt) = (true, DateTime.UtcNow.AddSeconds(0.5));
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip("Click to pick another color");
                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(new Vector4(kind.Color, 1f), NameOf(kind.Kind));
                    ImGui.TableNextColumn();
                    ImGui.SetNextItemWidth(-1);
                    ImGui.InputTextWithHint("##folder", "stays where it is", ref kind.Folder, 100);
                    if (ImGui.IsItemDeactivatedAfterEdit()) FoldersChanged();
                }
            }
        }

        if (ImGui.Checkbox("Color the folders in Penumbra", ref Config.ColorFolders))
        {
            SaveConfig();
            Paint(Config.ColorFolders);
        }
        var width = 220 * ImGui.GetIO().FontGlobalScale;
        ImGui.SetNextItemWidth(width);
        ImGui.InputTextWithHint("Put them all inside this folder", "none", ref Config.MainFolder, 100);
        if (ImGui.IsItemDeactivatedAfterEdit()) FoldersChanged();
        if (ImGui.Button("Back to how it was") && ImGui.GetIO().KeyCtrl)
        {
            Config.Folders = AutoSorterConfig.StartFolders();
            FoldersChanged();
            PaintSoon();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Hold Ctrl and click. This changes the names and colors above, it doesn't move mods.");
    }

    /// <summary>Every folder in Penumbra, also the ones people made themselves.</summary>
    private void DrawAllFolders()
    {
        if (DateTime.UtcNow >= readFoldersAt && paintAt == null)
        {
            // Folders can be made or renamed in Penumbra while this page is open.
            readFoldersAt = DateTime.UtcNow.AddSeconds(2);
            try { (allFolders, foldersProblem) = (FolderPainter.All(), string.Empty); }
            catch (Exception ex) { (allFolders, foldersProblem) = (new(), ex.InnerException?.Message ?? ex.Message); }
        }
        if (foldersProblem.Length > 0)
        {
            ImGui.TextWrapped($"I can't see your folders right now: {foldersProblem}");
            return;
        }
        ImGui.TextWrapped("Every folder you have in Penumbra. A color also goes to the folders inside, until you pick one for them too.");
        if (!Config.ColorFolders) ImGui.TextDisabled("Switch on \"Color the folders in Penumbra\" above to pick colors here.");
        ImGui.SetNextItemWidth(220 * ImGui.GetIO().FontGlobalScale);
        ImGui.InputTextWithHint("##search", "Search a folder", ref search, 100);

        var shown = allFolders.Where(f => f.Path.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        if (shown.Count == 0)
        {
            ImGui.TextDisabled(allFolders.Count == 0 ? "There are no folders yet." : "No folder is called that.");
            return;
        }
        var height = Math.Min(shown.Count, 12) * ImGui.GetFrameHeightWithSpacing() + 2 * ImGui.GetStyle().WindowPadding.Y;
        using var box = ImRaii.Child("all folders", new Vector2(0, height), true);
        if (!box) return;
        using var off = ImRaii.Disabled(!Config.ColorFolders);
        foreach (var (path, now) in shown) DrawFolder(path, now);
    }

    private void DrawFolder(string path, Vector3? now)
    {
        using var id = ImRaii.PushId(path);
        var kind = Config.Folders.Find(f => string.Equals(FolderFor(f.Kind), path, StringComparison.OrdinalIgnoreCase));
        var own = kind == null ? Config.OwnColors.Find(o => string.Equals(o.Folder, path, StringComparison.OrdinalIgnoreCase)) : null;
        var color = kind?.Color ?? own?.Color ?? now ?? Vector3.One;

        // Searched folders stand on their own, so those show the whole way to them.
        var indent = search.Length > 0 ? 0 : path.Count(l => l == '/') * ImGui.GetFrameHeight();
        if (indent > 0) ImGui.Indent(indent);
        if (ImGui.ColorEdit3("##color", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.PickerHueWheel | ImGuiColorEditFlags.NoTooltip))
        {
            if (kind != null) kind.Color = color;
            else if (own != null) own.Color = color;
            else Config.OwnColors.Add(new FolderColor { Folder = path, Color = color });
            cleared.Remove(path);
            (pickedColor, paintAt) = (true, DateTime.UtcNow.AddSeconds(0.5));
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Click to pick another color");
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(new Vector4(color, 1f), search.Length > 0 ? path : path[(path.LastIndexOf('/') + 1)..]);
        if (own != null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Reset"))
            {
                Config.OwnColors.Remove(own);
                cleared.Add(path);
                (pickedColor, paintAt) = (true, DateTime.UtcNow);
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Takes the color of the folder around it again, or Penumbra's own.");
        }
        if (indent > 0) ImGui.Unindent(indent);
    }

    /// <summary>The list of what would move was made for the folders from before.</summary>
    private void FoldersChanged()
    {
        look = null;
        SaveConfig();
    }

    private void DrawAllMods()
    {
        if (ImGui.Checkbox("Only mods that aren't in any folder yet", ref Config.OnlyLooseMods)) FoldersChanged();
        ImGui.SetNextItemWidth(220 * ImGui.GetIO().FontGlobalScale);
        ImGui.InputTextWithHint("Folders to leave alone", "such as Favorites, Old", ref Config.LeaveAlone, 400);
        if (ImGui.IsItemDeactivatedAfterEdit()) FoldersChanged();

        if (moves.Count > 0)
        {
            ImGui.TextUnformatted($"Moving mods, {moves.Count} to go...");
            return;
        }
        using (ImRaii.Disabled(looking != null))
            if (ImGui.Button(looking != null ? "Looking...###look" : "Look through my mods###look")) LookThrough();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Only shows a list. Nothing moves before you say so.");
        if (Config.LastBatch.Count > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button($"Put the last {Config.LastBatch.Count} back")) UndoBatch();
        }
        if (note.Length > 0) ImGui.TextDisabled(note);
        if (look is { } found) DrawPlans(found);
    }

    private void DrawPlans(Look found)
    {
        var wanted = found.Plans.Where(p => p.Wanted).ToList();
        ImGui.TextWrapped($"{found.Plans.Count} mods can move, {found.Right} stay where they are."
            + (found.Unknown.Count > 0 ? $" I can't tell what {found.Unknown.Count} mods are, so those stay too." : string.Empty));
        if (found.Unknown.Count > 0 && ImGui.IsItemHovered()) ImGui.SetTooltip(string.Join('\n', found.Unknown.Take(40)));
        if (found.Plans.Count == 0) return;
        using (ImRaii.Disabled(wanted.Count == 0))
            if (ImGui.Button($"Move {wanted.Count} mods###move"))
            {
                MovePlans(wanted);
                return;
            }

        foreach (var group in found.Plans.GroupBy(p => p.Kind))
        {
            using var id = ImRaii.PushId((int)group.Key);
            var all = group.All(p => p.Wanted);
            if (ImGui.Checkbox("##all", ref all))
                foreach (var plan in group) plan.Wanted = all;
            ImGui.SameLine();
            var color = Config.Folders.Find(f => f.Kind == group.Key)?.Color ?? Vector3.One;
            bool open;
            using (ImRaii.PushColor(ImGuiCol.Text, new Vector4(color, 1f)))
                open = ImGui.TreeNodeEx($"{group.First().Folder} ({group.Count()})###group");
            if (!open) continue;
            foreach (var plan in group)
            {
                ImGui.Checkbox($"{plan.Mod}##{plan.Mod}", ref plan.Wanted);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Now: {plan.From}");
            }
            ImGui.TreePop();
        }
    }
}
