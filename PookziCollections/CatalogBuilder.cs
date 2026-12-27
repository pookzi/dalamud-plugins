using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace PookziCollections;

/// <summary>Makes the list of everything there is to collect out of the game's own tables. Takes a moment, so not in the draw thread.</summary>
public static class CatalogBuilder
{
    private const uint LearnMount = 1322, LearnMinion = 853, LearnUnlock = 2633;

    public static Catalog Build(ExcelModule excel, SourceFinder sources)
    {
        var catalog = new Catalog();
        var teaches = new Dictionary<(uint Kind, uint Id), List<uint>>();
        var armoire = new Dictionary<uint, int>();
        foreach (var row in excel.GetSheet<Lumina.Excel.Sheets.Cabinet>())
            if (row.Item.RowId != 0) armoire[row.Item.RowId] = (int)row.RowId;

        var looks = new Dictionary<(GearSlot, uint, ulong, ulong), Look>();
        foreach (var item in excel.GetSheet<Item>())
        {
            if (item.ItemAction.ValueNullable is { } action && action.RowId != 0 && action.Action.RowId is LearnMount or LearnMinion or LearnUnlock)
            {
                var key = (action.Action.RowId, (uint)action.Data[0]);
                if (!teaches.TryGetValue(key, out var list)) teaches[key] = list = new List<uint>();
                list.Add(item.RowId);
            }

            if (!item.IsGlamorous || item.ModelMain == 0 || SlotOf(item) is not { } slot) continue;
            var name = item.Name.ExtractText();
            // "Dated" gear is from before the game was remade and nobody can get it.
            if (name.Length == 0 || name.StartsWith("Dated ", StringComparison.Ordinal)) continue;
            var piece = MakePiece(item, name, sources, armoire);
            catalog.Pieces[item.RowId] = piece;
            if (piece.Armoire >= 0) catalog.InArmoire.Add(piece);
            var category = slot is GearSlot.Weapon ? item.ItemUICategory.RowId : 0;
            var id = (slot, category, item.ModelMain, item.ModelSub);
            if (!looks.TryGetValue(id, out var look))
            {
                looks[id] = look = new Look { Slot = slot, Category = category };
                if (!catalog.Looks.TryGetValue(slot, out var all)) catalog.Looks[slot] = all = new List<Look>();
                all.Add(look);
            }
            look.Pieces.Add(piece);
        }

        // The newest gear first, as in the game's own lists of glamours people look for.
        foreach (var slot in catalog.Looks.Values)
        {
            foreach (var look in slot) look.Pieces.Sort((a, b) => a.Id.CompareTo(b.Id));
            slot.Sort((a, b) => b.Pieces[0].Id.CompareTo(a.Pieces[0].Id));
        }

        var categories = excel.GetSheet<ItemUICategory>();
        catalog.Weapons = catalog.Looks.GetValueOrDefault(GearSlot.Weapon, new List<Look>()).Select(l => l.Category).Distinct()
            .Select(c => (c, categories.TryGetRow(c, out var row) ? row.Name.ExtractText() : "")).Where(w => w.Item2.Length > 0)
            .OrderBy(w => w.Item2.Contains("Tool", StringComparison.Ordinal)).ThenBy(w => w.Item2, StringComparer.Ordinal).ToList();
        foreach (var (kind, _) in catalog.Weapons) catalog.WeaponIcons[kind] = (uint)categories.GetRow(kind).Icon;
        foreach (var (slot, row) in new (GearSlot, uint)[]
                 {
                     (GearSlot.Head, 34), (GearSlot.Body, 35), (GearSlot.Legs, 36), (GearSlot.Hands, 37), (GearSlot.Feet, 38), (GearSlot.Neck, 40),
                     (GearSlot.Ears, 41), (GearSlot.Wrists, 42), (GearSlot.Ring, 43), (GearSlot.OffHand, 11), (GearSlot.Weapon, 2),
                 })
            if (categories.TryGetRow(row, out var c)) catalog.SlotIcons[slot] = (uint)c.Icon;

        AddOutfits(excel, catalog);
        AddDyes(excel, catalog);
        AddCreatures(excel, catalog, teaches, sources);
        AddEmotes(excel, catalog, teaches, sources);
        return catalog;
    }

    private static Piece MakePiece(Item item, string name, SourceFinder sources, Dictionary<uint, int> armoire)
    {
        var piece = new Piece
        {
            Id = item.RowId, Name = name, Icon = item.Icon, ItemLevel = item.LevelItem.RowId, EquipLevel = item.LevelEquip,
            Rarity = item.Rarity, Dyes = item.DyeCount, Jobs = item.ClassJobCategory.RowId, Patch = sources.PatchOf(item.RowId),
            Armoire = armoire.GetValueOrDefault(item.RowId, -1), Sources = sources.Of(item.RowId),
        };
        piece.Words = string.Join('\n', piece.Sources.Select(s => $"{s.Label} {s.Text} {s.Detail}").Prepend(name)).ToLowerInvariant();
        return piece;
    }

    private static GearSlot? SlotOf(Item item)
    {
        if (item.EquipSlotCategory.RowId == 0 || item.EquipSlotCategory.ValueNullable is not { } s) return null;
        // Some robes also fill the hands, legs or feet; those belong to the body.
        if (s.MainHand > 0) return GearSlot.Weapon;
        if (s.OffHand > 0) return GearSlot.OffHand;
        if (s.Body > 0) return GearSlot.Body;
        if (s.Head > 0) return GearSlot.Head;
        if (s.Gloves > 0) return GearSlot.Hands;
        if (s.Legs > 0) return GearSlot.Legs;
        if (s.Feet > 0) return GearSlot.Feet;
        if (s.Ears > 0) return GearSlot.Ears;
        if (s.Neck > 0) return GearSlot.Neck;
        if (s.Wrists > 0) return GearSlot.Wrists;
        if (s.FingerL > 0 || s.FingerR > 0) return GearSlot.Ring;
        return null;
    }

    private static void AddOutfits(ExcelModule excel, Catalog catalog)
    {
        var items = excel.GetSheet<Item>();
        foreach (var set in excel.GetSheet<MirageStoreSetItem>())
        {
            if (set.RowId == 0 || !items.TryGetRow(set.RowId, out var item)) continue;
            var outfit = new Outfit { Id = set.RowId, Name = item.Name.ExtractText(), Icon = item.Icon };
            uint[] places =
            {
                set.MainHand.RowId, set.OffHand.RowId, set.Head.RowId, set.Body.RowId, set.Hands.RowId, set.Legs.RowId, set.Feet.RowId,
                set.Earrings.RowId, set.Necklace.RowId, set.Bracelets.RowId, set.Ring.RowId,
            };
            for (var place = 0; place < places.Length; place++)
            {
                if (places[place] == 0 || !catalog.Pieces.TryGetValue(places[place], out var piece)) continue;
                outfit.Pieces.Add((place, piece));
            }
            if (outfit.Name.Length == 0 || outfit.Pieces.Count == 0) continue;
            catalog.Outfits.Add(outfit);
            catalog.OutfitsById[outfit.Id] = outfit;
        }
        catalog.Outfits.Sort((a, b) => b.Pieces.Max(p => p.Piece.Id).CompareTo(a.Pieces.Max(p => p.Piece.Id)));
    }

    private static void AddDyes(ExcelModule excel, Catalog catalog)
    {
        foreach (var stain in excel.GetSheet<Stain>())
        {
            var (name, items) = (stain.Name.ExtractText(), stain.Item.Select(i => i.RowId).Where(i => i != 0).ToArray());
            if (stain.RowId == 0 || name.Length == 0 || items.Length == 0) continue;
            catalog.DyeList.Add(new Dye(stain.RowId, name, stain.Color, stain.Shade, stain.SubOrder, items));
        }
        catalog.DyeList.Sort((a, b) => (a.Shade, a.Order).CompareTo((b.Shade, b.Order)));
        foreach (var dye in catalog.DyeList) catalog.Dyes[dye.Id] = dye;
    }

    private static void AddCreatures(ExcelModule excel, Catalog catalog, Dictionary<(uint, uint), List<uint>> teaches, SourceFinder sources)
    {
        List<Source> From(uint kind, uint id, out string patch)
        {
            patch = "";
            if (!teaches.TryGetValue((kind, id), out var items)) return new List<Source>();
            patch = sources.PatchOf(items[0]);
            return items.SelectMany(sources.Of).Distinct().ToList();
        }

        var mountTexts = excel.GetSheet<MountTransient>();
        foreach (var mount in excel.GetSheet<Mount>())
        {
            if (mount.Order < 0 || mount.Icon == 0 || mount.Singular.IsEmpty) continue;
            var text = mountTexts.TryGetRow(mount.RowId, out var t) ? t : default(MountTransient?);
            catalog.Mounts.Add(new Creature
            {
                Id = mount.RowId, Name = Title(mount.Singular.ExtractText()), Icon = mount.Icon, Picture = BigPicture(mount.Icon),
                About = text?.DescriptionEnhanced.ExtractText() ?? "", Quote = text?.Tooltip.ExtractText() ?? "",
                Seats = mount.ExtraSeats + 1, Order = mount.UIPriority * 10000 + mount.Order,
                Sources = From(LearnMount, mount.RowId, out var patch), Patch = patch,
            });
        }

        var minionTexts = excel.GetSheet<CompanionTransient>();
        foreach (var minion in excel.GetSheet<Companion>())
        {
            if (minion.Order == 0 || minion.Icon == 0 || minion.Singular.IsEmpty) continue;
            var text = minionTexts.TryGetRow(minion.RowId, out var t) ? t : default(CompanionTransient?);
            catalog.Minions.Add(new Creature
            {
                Id = minion.RowId, Name = Title(minion.Singular.ExtractText()), Icon = minion.Icon, Picture = BigPicture(minion.Icon),
                About = text?.DescriptionEnhanced.ExtractText() ?? "", Quote = text?.Tooltip.ExtractText() ?? "",
                Order = minion.Order, Sources = From(LearnMinion, minion.RowId, out var patch), Patch = patch,
            });
        }
    }

    private static void AddEmotes(ExcelModule excel, Catalog catalog, Dictionary<(uint, uint), List<uint>> teaches, SourceFinder sources)
    {
        foreach (var emote in excel.GetSheet<Emote>())
        {
            // Emotes without an unlock are the ones everybody starts with.
            if (emote.Icon == 0 || emote.UnlockLink == 0 || emote.TextCommand.RowId == 0 || emote.Name.IsEmpty) continue;
            var from = new List<Source>(sources.EmoteQuests.GetValueOrDefault(emote.RowId, new List<Source>()));
            var patch = "";
            if (teaches.TryGetValue((LearnUnlock, emote.UnlockLink), out var items))
            {
                from.AddRange(items.SelectMany(sources.Of));
                patch = sources.PatchOf(items[0]);
            }
            var command = emote.TextCommand.ValueNullable?.Command.ExtractText() ?? "";
            catalog.Emotes.Add(new Creature
            {
                Id = emote.RowId, Name = emote.Name.ExtractText(), Icon = emote.Icon, Command = command, Patch = patch,
                About = emote.EmoteCategory.ValueNullable?.Name.ExtractText() ?? "", Order = emote.Order, Sources = from.Distinct().ToList(),
            });
        }
    }

    /// <summary>The game keeps a large picture of every mount and minion 64,000 numbers after its small icon.</summary>
    private static uint BigPicture(uint icon) => icon + 64000;

    private static string Title(string name)
    {
        var words = name.Split(' ');
        for (var i = 0; i < words.Length; i++)
            if (i == 0 || words[i] is not ("of" or "the" or "and" or "a" or "an" or "in" or "on" or "to" or "for" or "from" or "with")) words[i] = SourceFinder.Capital(words[i]);
        return string.Join(' ', words);
    }
}
