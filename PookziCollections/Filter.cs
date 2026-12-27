using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>The search box and the Filter button of a page.</summary>
public sealed class Filter
{
    private static readonly (SourceKind Kind, string Name)[] Names =
    {
        (SourceKind.Dungeon, "Dungeons"), (SourceKind.Trial, "Trials"), (SourceKind.Raid, "Raids"), (SourceKind.Duty, "Other duties"),
        (SourceKind.Monster, "Monsters and hunts"), (SourceKind.Fate, "FATEs"), (SourceKind.Treasure, "Treasure"), (SourceKind.Shop, "Vendors"),
        (SourceKind.Crafted, "Crafted and gathered"), (SourceKind.Quest, "Quests"), (SourceKind.Achievement, "Achievements"), (SourceKind.PvP, "PvP"),
        (SourceKind.GoldSaucer, "Gold Saucer"), (SourceKind.Venture, "Retainers and voyages"), (SourceKind.Event, "Seasonal events"),
        (SourceKind.OnlineStore, "Online Store"), (SourceKind.Other, "Other and unknown"),
    };

    private readonly HashSet<SourceKind> off = new();
    private string text = "";
    private string[] words = Array.Empty<string>();

    public bool Have = true, Missing = true, OnlyStarred;
    /// <summary>Things nobody can get anymore.</summary>
    public bool Gone;
    /// <summary>Goes up with every change, so that a page knows when to look again.</summary>
    public int Version { get; private set; }

    public bool Searching => words.Length > 0;

    public void Draw(Canvas c, string id, float x, float y, float w, float h, bool gone)
    {
        if (c.Search($"##search {id}", ref text, x, y, w - 86, h))
        {
            words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Version++;
        }
        if (c.Button("Filter", x + w - 78, y, 78, h)) ImGui.OpenPopup($"filter {id}");
        if (!ImGui.BeginPopup($"filter {id}")) return;
        var changed = ImGui.Checkbox("Collected", ref Have);
        changed |= ImGui.Checkbox("Not collected", ref Missing);
        changed |= ImGui.Checkbox("Only starred", ref OnlyStarred);
        if (gone) changed |= ImGui.Checkbox("Also what nobody can get anymore", ref Gone);
        ImGui.Separator();
        if (ImGui.SmallButton("All sources")) { off.Clear(); changed = true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("No sources"))
        {
            foreach (var (kind, _) in Names) off.Add(kind);
            changed = true;
        }
        foreach (var (kind, name) in Names)
        {
            var on = !off.Contains(kind);
            if (!ImGui.Checkbox(name, ref on)) continue;
            if (on) off.Remove(kind);
            else off.Add(kind);
            changed = true;
        }
        ImGui.EndPopup();
        if (changed) Version++;
    }

    /// <summary>Whether all searched words are in a text (in small letters).</summary>
    public bool Finds(string where) => words.All(word => where.Contains(word, StringComparison.Ordinal));

    public bool Allows(bool have, bool starred) => (have ? Have : Missing) && (starred || !OnlyStarred);

    public bool Allows(List<Source> sources)
    {
        if (sources.Count == 0) return !off.Contains(SourceKind.Other);
        foreach (var source in sources)
            if (source.Kind == SourceKind.Gone ? Gone : !off.Contains(source.Kind)) return true;
        return false;
    }
}
