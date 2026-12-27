using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PookziCollections;

/// <summary>
/// Where mounts, minions and emotes come from, as collected by the people of ffxivcollect.com (free to use for things that
/// aren't sold). It only downloads their public lists; nothing about the player is sent. Kept on disk for a week.
/// </summary>
public static class CollectSite
{
    public const string Address = "https://ffxivcollect.com";
    private const int KeepDays = 7;

    public sealed record Entry(string Patch, List<Source> Sources);

    /// <summary>The list for "mounts", "minions" or "emotes"; null when it can't be had. Then the game's own tables have to do.</summary>
    public static async Task<Dictionary<uint, Entry>?> Get(string what, string folder, CancellationToken stop)
    {
        var file = Path.Combine(folder, $"collections-{what}.json");
        var old = File.Exists(file);
        if (!old || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(KeepDays))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("PookziCollections/1.0");
                var text = await http.GetStringAsync($"{Address}/api/{what}", stop).ConfigureAwait(false);
                var fresh = Read(text);
                if (fresh.Count > 0)
                {
                    Directory.CreateDirectory(folder);
                    await File.WriteAllTextAsync(file, text, stop).ConfigureAwait(false);
                    return fresh;
                }
            }
            catch (Exception) when (!stop.IsCancellationRequested)
            {
                // Not online, or the site is down: an old list is better than none.
            }
        }
        if (!old) return null;
        try { return Read(await File.ReadAllTextAsync(file, stop).ConfigureAwait(false)); }
        catch (JsonException) { return null; }
    }

    public static Dictionary<uint, Entry> Read(string json)
    {
        var entries = new Dictionary<uint, Entry>();
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("results", out var results)) return entries;
        foreach (var one in results.EnumerateArray())
        {
            var sources = new List<Source>();
            if (one.TryGetProperty("sources", out var list))
                foreach (var source in list.EnumerateArray())
                {
                    var (type, text) = (Text(source, "type"), Text(source, "text"));
                    if (text.Length > 0) sources.Add(new Source(KindOf(type), type == "Premium" ? "Online Store" : type, text == "Online Store" ? "Square Enix store" : text));
                }
            entries[one.GetProperty("id").GetUInt32()] = new Entry(Text(one, "patch"), sources);
        }
        return entries;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

    private static SourceKind KindOf(string type) => type switch
    {
        "Dungeon" or "V&C Dungeon" => SourceKind.Dungeon,
        "Trial" => SourceKind.Trial,
        "Raid" or "Ultimate Raid" or "Chaotic Raid" => SourceKind.Raid,
        "Deep Dungeon" or "Eureka" or "Bozja" or "Occult Crescent" or "Cosmic Exploration" => SourceKind.Duty,
        "Hunts" => SourceKind.Monster,
        "FATE" => SourceKind.Fate,
        "Treasure Hunt" => SourceKind.Treasure,
        "Purchase" or "NPC" or "Allied Society" or "Skybuilders" or "Island Sanctuary" => SourceKind.Shop,
        "Crafting" or "Gathering" => SourceKind.Crafted,
        "Quest" => SourceKind.Quest,
        "Achievement" => SourceKind.Achievement,
        "PvP" => SourceKind.PvP,
        "Gold Saucer" => SourceKind.GoldSaucer,
        "Venture" or "Voyages" => SourceKind.Venture,
        "Event" => SourceKind.Event,
        "Premium" => SourceKind.OnlineStore,
        _ => SourceKind.Other,
    };

    /// <summary>Puts the site's sources in place of ours where it has any; it knows things that aren't in the game's files.</summary>
    public static void Apply(List<Creature> creatures, Dictionary<uint, Entry>? entries)
    {
        if (entries == null) return;
        // Other versions of the same minion, which nobody collects one by one.
        creatures.RemoveAll(c => c.Sources.Count == 0 && !entries.ContainsKey(c.Id));
        foreach (var creature in creatures)
        {
            if (!entries.TryGetValue(creature.Id, out var entry)) continue;
            if (entry.Sources.Count > 0)
            {
                // Ours say who sells it and where, so for shops they stay.
                var shops = creature.Sources.Where(s => s.Kind == SourceKind.Shop && s.Label != "Vendor" || s.Label == "Vendor" && s.Detail.Length > 0).ToList();
                creature.Sources = entry.Sources.Where(s => s.Kind != SourceKind.Shop || shops.Count == 0)
                    .Concat(shops.Where(s => !entry.Sources.Any(e => e.Kind != SourceKind.Shop && e.Text.Contains(s.Text.Split(',')[0], StringComparison.OrdinalIgnoreCase)))).ToList();
            }
            if (entry.Patch.Length > 0) creature.Patch = entry.Patch;
        }
    }
}
