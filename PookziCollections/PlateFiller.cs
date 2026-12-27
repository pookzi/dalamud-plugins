using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ItemFlag = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMiragePrismMiragePlateData.ItemFlag;
using ItemSource = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMiragePrismMiragePlateData.ItemSource;

namespace PookziCollections;

/// <summary>
/// Puts a plan into the plate that is open at the glamour dresser, with the same functions as clicking the pieces there. It never saves:
/// that stays the game's own button, so nothing is used up or changed until the player presses it.
/// </summary>
public sealed unsafe class PlateFiller
{
    private const uint HighQuality = 1_000_000;
    private const int MostTries = 12;
    private const long TryEveryMs = 150;

    private static readonly InventoryType[] Bags = { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 };

    private sealed record Wanted(int Place, string Name, ItemSource Source, uint SourceId, uint Stored, byte Has1, byte Has2, byte Want1, byte Want2);

    private readonly List<Wanted> wanted = new();
    private readonly List<string> problems = new();
    private Catalog catalog = new();
    private IReadOnlyDictionary<uint, Dye> dyes = new Dictionary<uint, Dye>();
    private uint game;
    private int tries;
    private long next;

    public bool Busy { get; private set; }
    /// <summary>What happened, for under the button.</summary>
    public string Result { get; private set; } = "";
    public bool Good { get; private set; }

    /// <summary>Whether a plate is open for changes, which the game only does at a glamour dresser.</summary>
    public static bool Ready()
    {
        var agent = AgentMiragePrismMiragePlate.Instance();
        return agent != null && agent->IsAgentActive() && agent->Data != null && agent->Data->SelectedMiragePlateIndex < 20
            && Svc.GameGui.GetAddonByName("MiragePrismMiragePlate") is { IsNull: false, IsVisible: true }
            && Svc.GameGui.GetAddonByName("MiragePrismPrismBox") is { IsNull: false, IsVisible: true };
    }

    /// <summary>The number of the plate that is open in the game, from 1.</summary>
    public static uint OpenPlate() => AgentMiragePrismMiragePlate.Instance()->Data->SelectedMiragePlateIndex + 1;

    public void Clear() => (Result, Good) = ("", false);

    public void Start(PlatePlan plan, Catalog everything, IReadOnlyDictionary<uint, Dye> allDyes)
    {
        (Result, Good, Busy) = ("", false, false);
        if (!Ready())
        {
            Result = "Open a glamour plate at your dresser first.";
            return;
        }
        (catalog, dyes) = (everything, allDyes);
        wanted.Clear();
        problems.Clear();
        for (var place = 0; place < PlatePlan.Places; place++)
        {
            if (plan.Items[place] == 0) continue;
            var name = catalog.Pieces.TryGetValue(plan.Items[place], out var piece) ? piece.Name : $"item {plan.Items[place]}";
            if (Find(place, plan.Items[place], name, (byte)plan.Dye1[place], (byte)plan.Dye2[place]) is { } found) wanted.Add(found);
            else if (piece is { Armoire: >= 0 } && !UIState.Instance()->Cabinet.IsCabinetLoaded()) problems.Add($"{name} (if it is in your armoire, open the armoire once)");
            else problems.Add($"{name} is not in your dresser");
        }
        if (wanted.Count == 0)
        {
            Result = plan.Empty ? "This plate is still empty." : "None of these pieces are in your dresser or armoire.";
            return;
        }
        game = AgentMiragePrismMiragePlate.Instance()->Data->SelectedMiragePlateIndex;
        (tries, next, Busy) = (0, 0, true);
    }

    /// <summary>Call this every frame. The game may load a piece a moment later, so it is tried a few times.</summary>
    public void Update()
    {
        if (!Busy || Environment.TickCount64 < next) return;
        next = Environment.TickCount64 + TryEveryMs;
        if (!Ready() || AgentMiragePrismMiragePlate.Instance()->Data->SelectedMiragePlateIndex != game)
        {
            (Busy, Result) = (false, "Stopped, because the plate was closed or changed.");
            return;
        }
        var missingDyes = new List<string>();
        var wrong = Put(missingDyes);
        if (wrong.Count > 0 && ++tries < MostTries) return;
        Busy = false;
        var left = problems.Concat(wrong.Select(w => $"{w.Name} did not go in")).Concat(missingDyes).ToList();
        Good = left.Count == 0;
        Result = Good ? $"Plate {game + 1} is filled. Press Save in the game to keep it." : $"Plate {game + 1} is filled, except: {string.Join("; ", left)}. Press Save in the game to keep it.";
    }

    /// <summary>The copy in the dresser that needs the fewest dyes, or the armoire.</summary>
    private Wanted? Find(int place, uint item, string name, byte want1, byte want2)
    {
        var dresser = MirageManager.Instance();
        Wanted? best = null;
        var bestCost = int.MaxValue;
        if (dresser != null)
        {
            var ids = dresser->PrismBoxItemIds;
            for (var i = 0; i < ids.Length; i++)
            {
                if (ids[i] == 0) continue;
                Wanted? found = null;
                if (ids[i] % HighQuality == item)
                    found = new Wanted(place, name, ItemSource.PrismBox, (uint)i, ids[i], dresser->PrismBoxStain0Ids[i], dresser->PrismBoxStain1Ids[i], want1, want2);
                else if (catalog.OutfitsById.TryGetValue(ids[i] % HighQuality, out var outfit))
                    foreach (var (where, piece) in outfit.Pieces)
                        if (piece.Id == item && dresser->IsSetSlotUnlocked((uint)i, where)) found = new Wanted(place, name, ItemSource.PrismBox, (uint)i, item, 0, 0, want1, want2);
                if (found == null) continue;
                var cost = (want1 != 0 && want1 != found.Has1 ? 1 : 0) + (want2 != 0 && want2 != found.Has2 ? 1 : 0);
                if (cost >= bestCost) continue;
                (best, bestCost) = (found, cost);
            }
        }
        if (best != null) return best;
        var cabinet = &UIState.Instance()->Cabinet;
        if (catalog.Pieces.TryGetValue(item, out var stored) && stored.Armoire >= 0 && cabinet->IsCabinetLoaded() && cabinet->IsItemInCabinet((uint)stored.Armoire))
            return new Wanted(place, name, ItemSource.Cabinet, (uint)stored.Armoire, item, 0, 0, want1, want2);
        return null;
    }

    private List<Wanted> Put(List<string> missingDyes)
    {
        var agent = AgentMiragePrismMiragePlate.Instance();
        var data = agent->Data;
        var (selected, context) = (data->SelectedItemIndex, data->ContextMenuItemIndex);
        var used = new Dictionary<(InventoryType, int), uint>();
        var wrong = new List<Wanted>();
        for (var place = 0; place < PlatePlan.Places; place++)
        {
            data->SelectedItemIndex = (uint)place;
            var one = wanted.FirstOrDefault(w => w.Place == place);
            if (one == null)
            {
                if (data->CurrentItems[place].ItemId != 0) agent->ClearItemData((uint)place);
                continue;
            }
            if (!Holds(data, one)) agent->SetSelectedItemData(one.Source, one.SourceId, one.Stored, one.Has1, one.Has2);
            if (!Holds(data, one))
            {
                wrong.Add(one);
                continue;
            }
            PutDyes(agent, one, used, missingDyes);
        }
        (data->SelectedItemIndex, data->ContextMenuItemIndex) = (selected, context);
        data->HasChanges = true;
        return wrong;
    }

    private static bool Holds(AgentMiragePrismMiragePlateData* data, Wanted one)
    {
        ref var now = ref data->CurrentItems[one.Place];
        return now.ItemId % HighQuality == one.Stored % HighQuality && now.Source == one.Source && now.SourceId == one.SourceId;
    }

    private void PutDyes(AgentMiragePrismMiragePlate* agent, Wanted one, Dictionary<(InventoryType, int), uint> used, List<string> missing)
    {
        var (item1, id1, color1) = Pick(one, one.Has1, one.Want1, used, missing);
        var (item2, id2, color2) = Pick(one, one.Has2, one.Want2, used, missing);
        if (color1 == one.Has1 && color2 == one.Has2) return;
        var data = agent->Data;
        data->ContextMenuItemIndex = (uint)one.Place;
        // The game can be late with loading which dyes a piece takes.
        if (color1 != 0) data->CurrentItems[one.Place].Flags |= ItemFlag.HasStain0;
        if (color2 != 0) data->CurrentItems[one.Place].Flags |= ItemFlag.HasStain1;
        agent->SetSelectedItemStains((InventoryItem*)item1, color1, id1, (InventoryItem*)item2, color2, id2);
    }

    /// <summary>The dye from the bags for one color. A color the piece has already needs none; a dye that isn't there leaves the piece as it is.</summary>
    private (nint Slot, uint Item, byte Color) Pick(Wanted one, byte has, byte want, Dictionary<(InventoryType, int), uint> used, List<string> missing)
    {
        if (want == 0 || want == has) return (0, dyes.TryGetValue(has, out var old) && old.Items.Length > 0 ? old.Items[0] : 0, has);
        if (!dyes.TryGetValue(want, out var dye)) return (0, 0, has);
        foreach (var type in Bags)
        {
            var bag = InventoryManager.Instance()->GetInventoryContainer(type);
            if (bag == null || !bag->IsLoaded) continue;
            for (var i = 0; i < bag->Size; i++)
            {
                var slot = bag->GetInventorySlot(i);
                if (slot == null || !dye.Items.Contains(slot->ItemId) || used.GetValueOrDefault((type, i)) >= slot->Quantity) continue;
                used[(type, i)] = used.GetValueOrDefault((type, i)) + 1;
                return ((nint)slot, slot->ItemId, want);
            }
        }
        missing.Add($"no {dye.Name} in your bags for {one.Name}");
        return (0, dyes.TryGetValue(has, out var stays) && stays.Items.Length > 0 ? stays.Items[0] : 0, has);
    }

    /// <summary>How many of a dye are in the bags.</summary>
    public static int CountDye(Dye dye)
    {
        var inventory = InventoryManager.Instance();
        return inventory == null ? 0 : dye.Items.Sum(i => inventory->GetInventoryItemCount(i));
    }

    /// <summary>What the player looks like now: the glamour of every worn piece, with its dyes.</summary>
    public static PlatePlan Worn(Catalog catalog)
    {
        var plan = new PlatePlan { Name = "What I wear" };
        var worn = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (worn == null || !worn->IsLoaded) return plan;
        // Place 5 was the belt.
        int[] from = { 0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12 };
        for (var place = 0; place < PlatePlan.Places; place++)
        {
            var slot = worn->GetInventorySlot(from[place]);
            if (slot == null || slot->ItemId == 0) continue;
            var item = (slot->GlamourId != 0 ? slot->GlamourId : slot->ItemId) % HighQuality;
            if (!catalog.Pieces.ContainsKey(item)) continue;
            (plan.Items[place], plan.Dye1[place], plan.Dye2[place]) = (item, slot->Stains[0], slot->Stains[1]);
        }
        return plan;
    }
}
