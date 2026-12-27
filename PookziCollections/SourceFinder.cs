using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace PookziCollections;

/// <summary>
/// Finds out where items come from. Shops, crafting, quests and achievements are read from the game itself, so they are
/// up to date after a patch. Drops are not in the game's files; those come from the list in Media.
/// </summary>
public sealed class SourceFinder
{
    private const int CoffersDeep = 2;

    private readonly ExcelModule excel;
    private readonly Dictionary<uint, List<Source>> found = new();
    private readonly Dictionary<uint, List<uint>> coffers = new();
    private readonly List<(uint From, uint To, string Patch)> patches = new();
    private readonly Dictionary<uint, List<uint>> shopNpcs = new();
    private readonly Dictionary<uint, uint> npcTerritory = new();
    private readonly HashSet<uint> gone = new();
    /// <summary>Quests that teach an emote, by emote.</summary>
    public Dictionary<uint, List<Source>> EmoteQuests { get; } = new();

    public SourceFinder(ExcelModule excel, string dropsFile)
    {
        this.excel = excel;
        ReadDrops(dropsFile);
        FindNpcs();
        AddShops();
        AddCrafting();
        AddQuests();
        AddAchievements();
    }

    public int ItemsWithSource => found.Count;

    /// <summary>Every way to get an item, the ones worth knowing first.</summary>
    public List<Source> Of(uint item) => Of(item, CoffersDeep);

    private List<Source> Of(uint item, int deep)
    {
        var list = found.TryGetValue(item, out var own) ? own.Distinct().ToList() : new List<Source>();
        if (deep > 0 && coffers.TryGetValue(item, out var boxes))
        {
            foreach (var box in boxes.Distinct().Take(4))
            {
                var name = ItemName(box);
                if (name.Length == 0) continue;
                var ways = Of(box, deep - 1).Where(s => s.Kind != SourceKind.Gone).Take(2).ToList();
                if (ways.Count == 0) list.Add(new Source(SourceKind.Other, "Inside", name));
                foreach (var way in ways)
                    list.Add(way with { Detail = way.Detail.Length > 0 ? $"{way.Detail}, inside {name}" : $"inside {name}" });
            }
        }
        if (list.Count == 0 && gone.Contains(item)) list.Add(new Source(SourceKind.Gone, "No longer available", "Can't be obtained anymore"));
        return Tidy(list);
    }

    /// <summary>One line for the same duty with and without its coffer, and one for all vendors that ask the same price.</summary>
    private static List<Source> Tidy(List<Source> list)
    {
        var tidy = new List<Source>();
        foreach (var same in list.Distinct().GroupBy(s => s.Kind == SourceKind.Shop ? (s.Kind, s.Label, s.Detail) : (s.Kind, s.Label, s.Text)))
        {
            // The one without a coffer, or the vendor whose place is known.
            var best = same.OrderBy(s => s.Kind == SourceKind.Shop ? s.Text.Contains(", ") ? 0 : 1 : s.Detail.Contains("inside ") ? 2 : s.Detail.Length > 0 ? 0 : 1).First();
            var others = same.Count() - 1;
            tidy.Add(best.Kind == SourceKind.Shop && best.Detail.Length > 0 && others > 0 ? best with { Text = $"{best.Text} and {others} more" } : best);
        }
        return tidy.OrderBy(s => IsBuyingBack(s) ? 70 : Rank(s.Kind)).ToList();
    }

    /// <summary>These two only sell what you had before.</summary>
    private static bool IsBuyingBack(Source s) => s.Text.StartsWith("Calamity salvager", StringComparison.Ordinal) || s.Text.StartsWith("Recompense officer", StringComparison.Ordinal);

    private static int Rank(SourceKind kind) => kind switch
    {
        SourceKind.OnlineStore => 90,
        SourceKind.Venture => 80,
        SourceKind.Other => 85,
        SourceKind.Gone => 99,
        _ => (int)kind,
    };

    public string PatchOf(uint item)
    {
        foreach (var (from, to, patch) in patches)
            if (item >= from && item <= to) return patch;
        return "";
    }

    private void Add(uint item, Source source)
    {
        if (item == 0 || source.Text.Length == 0) return;
        if (!found.TryGetValue(item, out var list)) found[item] = list = new List<Source>();
        list.Add(source);
    }

    private string ItemName(uint id) => excel.GetSheet<Item>().TryGetRow(id, out var row) ? row.Name.ExtractText() : "";

    // ---- Drops ----

    private void ReadDrops(string file)
    {
        if (!File.Exists(file)) return;
        var duties = excel.GetSheet<ContentFinderCondition>();
        var enemies = excel.GetSheet<BNpcName>();
        var fates = excel.GetSheet<Fate>();
        var bosses = new Dictionary<(uint Duty, uint Fight), List<string>>();
        var lines = File.ReadAllLines(file).Where(l => l.Length > 2 && l[0] != '#').Select(l => l.Split(',')).ToList();

        foreach (var p in lines.Where(p => p[0] == "B" && p.Length > 3))
        {
            if (!enemies.TryGetRow(Num(p[3]), out var enemy)) continue;
            var key = (Num(p[1]), Num(p[2]));
            if (!bosses.TryGetValue(key, out var names)) bosses[key] = names = new List<string>();
            names.Add(Capital(enemy.Singular.ExtractText()));
        }

        foreach (var p in lines)
        {
            var id = Num(p[1]);
            switch (p[0])
            {
                case "D" when duties.TryGetRow(Num(p[2]), out var duty):
                {
                    var name = Capital(duty.Name.ExtractText());
                    var (kind, label) = DutyKind(duty.ContentType.RowId);
                    var who = p.Length > 3 && p[3].Length > 0 && bosses.TryGetValue((Num(p[2]), Num(p[3])), out var boss) ? string.Join(" & ", boss.Distinct().Take(2)) : "";
                    Add(id, new Source(kind, label, name, who));
                    break;
                }
                case "M" when enemies.TryGetRow(Num(p[2]), out var enemy):
                    Add(id, new Source(SourceKind.Monster, "Monster", Capital(enemy.Singular.ExtractText())));
                    break;
                case "F" when fates.TryGetRow(Num(p[2]), out var fate):
                    Add(id, new Source(SourceKind.Fate, "FATE", fate.Name.ExtractText()));
                    break;
                case "S":
                {
                    var cents = Num(p[2]);
                    Add(id, new Source(SourceKind.OnlineStore, "Online Store", cents > 0 ? $"${(cents / 100m).ToString("0.00", CultureInfo.InvariantCulture)}" : "Square Enix store"));
                    break;
                }
                case "C":
                    if (!coffers.TryGetValue(id, out var boxes)) coffers[id] = boxes = new List<uint>();
                    boxes.Add(Num(p[2]));
                    break;
                case "T":
                    Add(id, DeepPlace(p[2]));
                    break;
                case "P":
                    Add(id, new Source(SourceKind.Treasure, "Treasure coffer", FieldPlace(p[2])));
                    break;
                case "R":
                    Add(id, new Source(SourceKind.Quest, "Relic", Relic(p[2])));
                    break;
                case "V":
                    Add(id, new Source(SourceKind.Venture, "Retainer", "Brought back from ventures"));
                    break;
                case "W":
                    Add(id, new Source(SourceKind.Venture, "Voyages", "Free company airship or submersible"));
                    break;
                case "U":
                    gone.Add(id);
                    break;
                case "N":
                    npcTerritory[id] = Num(p[2]);
                    break;
                case "E":
                    Link(Num(p[2]), id);
                    break;
                case "A":
                    patches.Add((id, Num(p[2]), p[3]));
                    break;
            }
        }
    }

    private static Source DeepPlace(string code) => code switch
    {
        "4" => new Source(SourceKind.Other, "Gardening", "Grown in a garden"),
        "8" => new Source(SourceKind.Duty, "Deep Dungeon", "Palace of the Dead"),
        "9" => new Source(SourceKind.Duty, "Deep Dungeon", "Heaven-on-High"),
        "10" => new Source(SourceKind.Duty, "Deep Dungeon", "Eureka Orthos"),
        "17" => new Source(SourceKind.Duty, "Deep Dungeon", "Pilgrim's Traverse"),
        "11" => new Source(SourceKind.Duty, "Eureka", "Anemos"),
        "12" => new Source(SourceKind.Duty, "Eureka", "Pagos"),
        "13" => new Source(SourceKind.Duty, "Eureka", "Pyros"),
        "14" => new Source(SourceKind.Duty, "Eureka", "Hydatos"),
        "15" => new Source(SourceKind.Duty, "Bozja", "Bozjan Southern Front"),
        "18" => new Source(SourceKind.Duty, "Cosmic Exploration", "Oizys"),
        "19" => new Source(SourceKind.Duty, "Cosmic Exploration", "Auxesia"),
        _ => new Source(SourceKind.Other, "Other", ""),
    };

    /// <summary>Weapons (w) and tools (t) that are made better step by step.</summary>
    private static string Relic(string code) => code switch
    {
        "w1" => "Zodiac weapons (A Realm Reborn)",
        "w2" => "Anima weapons (Heavensward)",
        "w3" => "Eurekan weapons (Stormblood)",
        "w4" => "Resistance weapons (Shadowbringers)",
        "w5" => "Manderville weapons (Endwalker)",
        "w6" => "Phantom weapons (Dawntrail)",
        "t1" => "Mastercraft tools (A Realm Reborn)",
        "t2" => "Skysteel tools (Shadowbringers)",
        "t3" => "Resplendent tools (Shadowbringers)",
        "t4" => "Splendorous tools (Endwalker)",
        "t5" => "Cosmic tools (Dawntrail)",
        _ => "",
    };

    private static string FieldPlace(string code) => code.StartsWith("Occult", StringComparison.Ordinal) ? "Occult Crescent" : $"Eureka {code}";

    private static (SourceKind, string) DutyKind(uint contentType) => contentType switch
    {
        2 => (SourceKind.Dungeon, "Dungeon"),
        4 => (SourceKind.Trial, "Trial"),
        5 => (SourceKind.Raid, "Raid"),
        28 => (SourceKind.Raid, "Ultimate Raid"),
        37 => (SourceKind.Raid, "Chaotic Raid"),
        9 => (SourceKind.Treasure, "Treasure Hunt"),
        6 => (SourceKind.PvP, "PvP"),
        19 => (SourceKind.GoldSaucer, "Gold Saucer"),
        21 => (SourceKind.Duty, "Deep Dungeon"),
        30 => (SourceKind.Dungeon, "Variant & Criterion"),
        _ => (SourceKind.Duty, "Duty"),
    };

    // ---- Shops ----

    private void Link(uint shop, uint npc)
    {
        if (!shopNpcs.TryGetValue(shop, out var list)) shopNpcs[shop] = list = new List<uint>();
        if (!list.Contains(npc)) list.Add(npc);
    }

    /// <summary>Which people sell what, and where they stand. The number of a shop says what kind of thing it is.</summary>
    private void FindNpcs()
    {
        var topics = excel.GetSheet<TopicSelect>();
        var handlers = excel.GetSheet<PreHandler>();
        var talks = excel.GetSheet<CustomTalk>();
        var inclusions = excel.GetSheet<InclusionShop>();
        var series = excel.GetSubrowSheet<InclusionShopSeries>();

        void Follow(uint id, uint npc, int deep)
        {
            if (id == 0 || deep > 4) return;
            switch (id >> 16)
            {
                case 0x04 or 0x1B or 0x2A:
                    Link(id, npc);
                    break;
                case 0x0B when talks.TryGetRow(id, out var talk):
                    foreach (var line in talk.Script)
                        if (line.ScriptArg >> 16 is 0x04 or 0x1B or 0x2A or 0x3A) Follow(line.ScriptArg, npc, deep + 1);
                    if (talk.SpecialLinks.RowId != id) Follow(talk.SpecialLinks.RowId, npc, deep + 1);
                    break;
                case 0x32 when topics.TryGetRow(id, out var topic):
                    foreach (var shop in topic.Shop) Follow(shop.RowId, npc, deep + 1);
                    break;
                case 0x36 when handlers.TryGetRow(id, out var handler):
                    Follow(handler.Target.RowId, npc, deep + 1);
                    break;
                case 0x3A when inclusions.TryGetRow(id, out var inclusion):
                    foreach (var category in inclusion.Category)
                    {
                        if (category.RowId == 0 || category.ValueNullable is not { } c) continue;
                        if (!series.TryGetRow(c.InclusionShopSeries.RowId, out var rows)) continue;
                        foreach (var row in rows) Follow(row.SpecialShop.RowId, npc, deep + 1);
                    }
                    break;
            }
        }

        foreach (var npc in excel.GetSheet<ENpcBase>())
            foreach (var data in npc.ENpcData)
            {
                if (data.RowId == 0) continue;
                Follow(data.RowId, npc.RowId, 0);
            }

        foreach (var level in excel.GetSheet<Level>())
            if (level.Type == 8 && level.Object.RowId != 0) npcTerritory.TryAdd(level.Object.RowId, level.Territory.RowId);
    }

    private readonly Dictionary<uint, string> sellers = new();

    /// <summary>"Auriana, Mor Dhona" or an empty text when nobody is known to have this shop.</summary>
    private string Seller(uint shop)
    {
        if (sellers.TryGetValue(shop, out var text)) return text;
        text = "";
        if (shopNpcs.TryGetValue(shop, out var npcs))
        {
            var people = excel.GetSheet<ENpcResident>();
            var places = excel.GetSheet<TerritoryType>();
            var best = npcs.OrderBy(n => npcTerritory.ContainsKey(n) ? 0 : 1).ThenBy(n => n);
            foreach (var npc in best)
            {
                if (!people.TryGetRow(npc, out var person)) continue;
                var name = Capital(person.Singular.ExtractText());
                if (name.Length == 0) continue;
                var where = npcTerritory.TryGetValue(npc, out var t) && places.TryGetRow(t, out var place) ? place.PlaceName.ValueNullable?.Name.ExtractText() ?? "" : "";
                text = where.Length > 0 ? $"{name}, {where}" : name;
                break;
            }
        }
        return sellers[shop] = text;
    }

    private void AddShops()
    {
        var items = excel.GetSheet<Item>();
        foreach (var shop in excel.GetSubrowSheet<GilShopItem>())
        {
            var seller = Seller(shop.RowId);
            // Shops nobody has are left over from old patches.
            if (seller.Length == 0) continue;
            foreach (var row in shop)
                if (items.TryGetRow(row.Item.RowId, out var item))
                    Add(item.RowId, new Source(SourceKind.Shop, "Vendor", seller, $"{item.PriceMid.ToString("N0", CultureInfo.InvariantCulture)} gil"));
        }

        var stones = new Dictionary<uint, uint>();
        foreach (var stone in excel.GetSheet<TomestonesItem>())
            if (stone.Tomestones.RowId != 0) stones[stone.Tomestones.RowId] = stone.Item.RowId;

        foreach (var shop in excel.GetSheet<SpecialShop>())
        {
            var seller = Seller(shop.RowId);
            var festival = shop.RequiredFestival.RowId != 0;
            foreach (var entry in shop.Item)
            {
                var costs = new List<string>();
                var kind = SourceKind.Shop;
                foreach (var cost in entry.ItemCosts)
                {
                    if (cost.CurrencyCost == 0) continue;
                    var currency = Currency(cost.CostType, cost.ItemCost.RowId, stones);
                    if (currency == 0 || !items.TryGetRow(currency, out var coin)) continue;
                    var name = (cost.CurrencyCost == 1 ? coin.Singular : coin.Plural).ExtractText();
                    costs.Add($"{cost.CurrencyCost.ToString("N0", CultureInfo.InvariantCulture)} {(name.Length > 0 ? name : coin.Name.ExtractText())}");
                    kind = KindOfCurrency(currency, kind);
                }
                if (costs.Count == 0) continue;
                if (festival) kind = SourceKind.Event;
                var label = kind switch { SourceKind.PvP => "PvP", SourceKind.GoldSaucer => "Gold Saucer", SourceKind.Event => "Event", _ => "Vendor" };
                var price = string.Join(" + ", costs);
                foreach (var got in entry.ReceiveItems)
                {
                    if (got.Item.RowId == 0) continue;
                    Add(got.Item.RowId, seller.Length > 0 ? new Source(kind, label, seller, price) : new Source(kind, label, price));
                }
            }
        }

        var ranks = excel.GetSheet<GCScripShopCategory>();
        foreach (var shop in excel.GetSubrowSheet<GCScripShopItem>())
        {
            var company = ranks.TryGetRow(shop.RowId, out var category) ? category.GrandCompany.ValueNullable?.Name.ExtractText() ?? "" : "";
            foreach (var row in shop)
                if (row.Item.RowId != 0 && company.Length > 0)
                    Add(row.Item.RowId, new Source(SourceKind.Shop, "Grand Company", Capital(company), $"{row.CostGCSeals.ToString("N0", CultureInfo.InvariantCulture)} company seals"));
        }

        foreach (var shop in excel.GetSheet<FccShop>())
            foreach (var row in shop.ItemData)
                if (row.Item.RowId != 0)
                    Add(row.Item.RowId, new Source(SourceKind.Shop, "Free Company", "Company credit shop", $"{row.Cost.ToString("N0", CultureInfo.InvariantCulture)} credits"));
    }

    private static uint Currency(byte type, uint id, Dictionary<uint, uint> stones) => type switch
    {
        0 or 1 => id,
        2 => stones.GetValueOrDefault(id),
        3 => id switch { 1 => 25199, 2 => 33913, 3 => 25200, 4 => 33914, 5 => 10307, 6 => 41784, 7 => 41785, _ => 0 },
        _ => 0,
    };

    private static SourceKind KindOfCurrency(uint item, SourceKind otherwise) => item switch
    {
        25 or 36656 => SourceKind.PvP,
        29 or 41629 => SourceKind.GoldSaucer,
        _ => otherwise,
    };

    // ---- The rest ----

    private void AddCrafting()
    {
        string[] jobs = { "Carpenter", "Blacksmith", "Armorer", "Goldsmith", "Leatherworker", "Weaver", "Alchemist", "Culinarian" };
        foreach (var recipe in excel.GetSheet<Recipe>())
        {
            if (recipe.ItemResult.RowId == 0) continue;
            var job = recipe.CraftType.RowId < jobs.Length ? jobs[recipe.CraftType.RowId] : recipe.CraftType.ValueNullable?.Name.ExtractText() ?? "";
            var level = recipe.RecipeLevelTable.ValueNullable?.ClassJobLevel ?? 0;
            Add(recipe.ItemResult.RowId, new Source(SourceKind.Crafted, "Crafted", job, level > 0 ? $"level {level}" : ""));
        }
    }

    private void AddQuests()
    {
        foreach (var quest in excel.GetSheet<Quest>())
        {
            var name = QuestName(quest.Name.ExtractText());
            if (name.Length == 0) continue;
            var where = quest.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
            var kind = quest.Festival.RowId != 0 ? SourceKind.Event : SourceKind.Quest;
            var source = new Source(kind, kind == SourceKind.Event ? "Event quest" : "Quest", name, where);
            if (quest.EmoteReward.RowId != 0)
            {
                if (!EmoteQuests.TryGetValue(quest.EmoteReward.RowId, out var list)) EmoteQuests[quest.EmoteReward.RowId] = list = new List<Source>();
                list.Add(source);
            }
            foreach (var item in quest.Reward)
                if (item.Is<Item>()) Add(item.RowId, source);
            foreach (var item in quest.OptionalItemReward) Add(item.RowId, source);
        }
    }

    /// <summary>Some quests have a symbol of the game's own font in front of their name, which other fonts don't have.</summary>
    private static string QuestName(string name) => new string(name.Where(c => c is < '\uE000' or > '\uF8FF').ToArray()).Trim();

    private void AddAchievements()
    {
        foreach (var achievement in excel.GetSheet<Achievement>())
            if (achievement.Item.RowId != 0)
                Add(achievement.Item.RowId, new Source(SourceKind.Achievement, "Achievement", achievement.Name.ExtractText(), achievement.Description.ExtractText()));
    }

    private static uint Num(string text) => uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>The game writes names as they are inside a sentence ("the Praetorium").</summary>
    public static string Capital(string text) => text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text[1..] : text;
}
