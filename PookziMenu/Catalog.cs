using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using SlotType = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;

namespace PookziMenu;

/// <summary>Something that can be put in a list. Section is the heading it stands under.</summary>
internal readonly record struct Choice(string Section, SlotType Type, uint Id, uint Icon, string Name, string Search);

/// <summary>What this character has, for picking from.</summary>
internal static unsafe class Catalog
{
    private const uint Teleport = 7, Return = 8, MountRoulette = 9, MinionRoulette = 10, FlyingRoulette = 24;

    public static List<Choice> For(Group group) => group switch
    {
        Group.Jobs => GearSets().ToList(),
        Group.Emotes => Emotes().ToList(),
        Group.Mounts => General("Roulettes", id => id is MountRoulette or MinionRoulette or FlyingRoulette).Concat(Mounts()).Concat(Minions()).Concat(Ornaments()).Concat(Glasses()).ToList(),
        Group.Items => Items(),
        Group.Travel => General("Travel", id => id is Teleport or Return).Concat(Macros()).ToList(),
        _ => General("General", id => id is not (Teleport or Return or MountRoulette or MinionRoulette or FlyingRoulette)).Concat(Commands()).Concat(Macros()).ToList(),
    };

    private static Choice Make(string section, SlotType type, uint id, uint icon, string name, string more = "") =>
        new(section, type, id, icon, name, $"{name} {more}");

    private static string Capital(string name) => name.Length == 0 ? name : char.ToUpper(name[0]) + name[1..];

    private static IEnumerable<Choice> GearSets() =>
        Menu.GearSets().Select(s => Make("Gear sets", SlotType.GearSet, s.Id, 62000 + s.Job, $"{s.Id + 1}. {s.Name}",
            Svc.Data.GetExcelSheet<ClassJob>().TryGetRow(s.Job, out var job) ? job.Name.ExtractText() : ""));

    private static IEnumerable<Choice> Emotes() =>
        from e in Svc.Data.GetExcelSheet<Emote>()
        let name = e.Name.ExtractText()
        where e.Icon != 0 && e.Order != 0 && name.Length > 0 && Svc.Unlocks.IsEmoteUnlocked(e)
        orderby e.EmoteCategory.RowId, e.Order
        select Make(e.EmoteCategory.ValueNullable?.Name.ExtractText() ?? "Emotes", SlotType.Emote, e.RowId, e.Icon, name, e.TextCommand.ValueNullable?.Command.ExtractText() ?? "");

    private static IEnumerable<Choice> Mounts() =>
        from m in Svc.Data.GetExcelSheet<Mount>()
        let name = Capital(m.Singular.ExtractText())
        where m.Icon != 0 && name.Length > 0 && Svc.Unlocks.IsMountUnlocked(m)
        orderby name
        select Make("Mounts", SlotType.Mount, m.RowId, m.Icon, name);

    private static IEnumerable<Choice> Minions() =>
        from c in Svc.Data.GetExcelSheet<Companion>()
        let name = Capital(c.Singular.ExtractText())
        where c.Icon != 0 && name.Length > 0 && Svc.Unlocks.IsCompanionUnlocked(c)
        orderby name
        select Make("Minions", SlotType.Companion, c.RowId, c.Icon, name);

    private static IEnumerable<Choice> Ornaments() =>
        from o in Svc.Data.GetExcelSheet<Ornament>()
        let name = Capital(o.Singular.ExtractText())
        where o.Icon != 0 && name.Length > 0 && Svc.Unlocks.IsOrnamentUnlocked(o)
        orderby name
        select Make("Fashion accessories", SlotType.Ornament, o.RowId, o.Icon, name);

    private static IEnumerable<Choice> Glasses() =>
        from g in Svc.Data.GetExcelSheet<Glasses>()
        let name = g.Name.ExtractText()
        where g.Icon > 0 && name.Length > 0 && Svc.Unlocks.IsGlassesUnlocked(g)
        orderby name
        select Make("Facewear", SlotType.Glasses, g.RowId, (uint)g.Icon, name);

    private static IEnumerable<Choice> General(string section, Func<uint, bool> wanted) =>
        from a in Svc.Data.GetExcelSheet<GeneralAction>()
        let name = a.Name.ExtractText()
        where a.Icon > 0 && name.Length > 0 && wanted(a.RowId) && Svc.Unlocks.IsGeneralActionUnlocked(a)
        orderby a.UIPriority
        select Make(section, SlotType.GeneralAction, a.RowId, (uint)a.Icon, name);

    private static IEnumerable<Choice> Commands() =>
        from c in Svc.Data.GetExcelSheet<MainCommand>()
        let name = c.Name.ExtractText()
        where c.Icon > 0 && name.Length > 0
        orderby c.MainCommandCategory.RowId, c.SortID
        select Make("Main menu", SlotType.MainCommand, c.RowId, (uint)c.Icon, name);

    /// <summary>Everything in the bags that can be used.</summary>
    private static List<Choice> Items()
    {
        var result = new List<Choice>();
        var seen = new HashSet<uint>();
        var bags = InventoryManager.Instance();
        if (bags == null) return result;
        foreach (var type in new[] { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
        {
            var bag = bags->GetInventoryContainer(type);
            if (bag == null) continue;
            for (var i = 0; i < bag->Size; i++)
            {
                var slot = bag->GetInventorySlot(i);
                if (slot == null || slot->ItemId == 0) continue;
                var hq = slot->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality);
                var id = slot->ItemId + (hq ? 1_000_000u : 0u);
                if (!seen.Add(id) || !Svc.Data.GetExcelSheet<Item>().TryGetRow(slot->ItemId, out var item) || item.ItemAction.RowId == 0) continue;
                result.Add(Make("In your bags", SlotType.Item, id, item.Icon, item.Name.ExtractText() + (hq ? " (HQ)" : "")));
            }
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    private static List<Choice> Macros()
    {
        const uint shared = 256;
        var result = new List<Choice>();
        var module = RaptureMacroModule.Instance();
        if (module == null) return result;
        for (var set = 0u; set < 2; set++)
        for (var i = 0u; i < 100; i++)
        {
            var macro = module->GetMacro(set, i);
            if (macro == null || !macro->IsNotEmpty()) continue;
            var name = macro->Name.ToString();
            result.Add(Make(set == 0 ? "Macros" : "Shared macros", SlotType.Macro, i + set * shared, macro->IconId, name.Length > 0 ? name : $"Macro {i}"));
        }
        return result;
    }
}
