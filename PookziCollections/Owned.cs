using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace PookziCollections;

/// <summary>What the player has. Only reads; call it from the game's own thread.</summary>
public sealed unsafe class Owned(Func<uint, bool> isOutfit, Func<uint, uint> kindOf)
{
    private const uint HighQuality = 1_000_000;

    private static readonly InventoryType[] Bags =
    {
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4, InventoryType.EquippedItems,
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
        InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    };

    private const int SetPlaces = 11;

    // What was in the dresser when it was last open: the item, and for an outfit which pieces are there. The game doesn't always remember it.
    private List<(uint Item, uint Places)> remembered = new();
    private ulong rememberedFor;

    private readonly HashSet<uint> stored = new(), carried = new(), armoire = new();

    /// <summary>False until the game has seen the inside of the glamour dresser once on this character.</summary>
    public bool KnowsDresser { get; private set; }
    public bool KnowsArmoire { get; private set; }
    public int DresserItems { get; private set; }
    /// <summary>Goes up when something was added or taken out.</summary>
    public int Version { get; private set; }

    /// <summary>In the glamour dresser or the armoire, so ready to be used as a glamour.</summary>
    public bool IsStored(uint item) => stored.Contains(item);
    public bool InArmoire(uint item) => armoire.Contains(item);
    /// <summary>In the bags, worn, or with the chocobo or a retainer.</summary>
    public bool IsCarried(uint item) => carried.Contains(item);
    /// <summary>Counts as collected: the player has it, wherever it is.</summary>
    public bool Has(uint item) => stored.Contains(item) || carried.Contains(item);
    public int StoredCount => stored.Count;
    public int CarriedCount => carried.Count;
    public int Retainers { get; private set; }
    /// <summary>The kind of weapon the player holds in the main hand, which goes with the job.</summary>
    public uint WeaponKind => weapon == 0 ? 0 : kindOf(weapon);
    private uint weapon;

    public static bool HasMount(uint id) => PlayerState.Instance()->IsMountUnlocked(id);
    public static bool HasMinion(uint id) => UIState.Instance()->IsCompanionUnlocked(id);
    public static bool HasEmote(uint id) => UIState.Instance()->IsEmoteUnlocked((ushort)id);

    public void Refresh(Catalog catalog)
    {
        var (before, beforeCarried) = (stored.Count, carried.Count);
        stored.Clear();
        carried.Clear();
        armoire.Clear();
        ReadDresser(catalog);
        ReadArmoire(catalog);
        ReadBags();
        if (before != stored.Count || beforeCarried != carried.Count) Version++;
    }

    private static string MemoryFile(string folder, ulong character) => Path.Combine(folder, $"collections-dresser-{character:X}.txt");

    /// <summary>Keeps what is in the glamour dresser while the game has it loaded, also when the window is closed.</summary>
    public void Remember(string folder)
    {
        var character = PlayerState.Instance()->ContentId;
        if (character == 0) return;
        if (character != rememberedFor)
        {
            (rememberedFor, remembered) = (character, Load(MemoryFile(folder, character)));
            Version++;
        }
        var dresser = MirageManager.Instance();
        if (dresser == null || !dresser->PrismBoxLoaded) return;
        var ids = dresser->PrismBoxItemIds;
        var now = new List<(uint, uint)>();
        for (var i = 0; i < ids.Length; i++)
        {
            if (ids[i] == 0) continue;
            var places = 0u;
            if (isOutfit(ids[i] % HighQuality))
                for (var place = 0; place < SetPlaces; place++)
                    if (dresser->IsSetSlotUnlocked((uint)i, place)) places |= 1u << place;
            now.Add((ids[i] % HighQuality, places));
        }
        if (now.Count == 0 || now.SequenceEqual(remembered)) return;
        remembered = now;
        Version++;
        try { File.WriteAllLines(MemoryFile(folder, character), now.Select(n => $"{n.Item1},{n.Item2}")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* then only until the game closes */ }
    }

    private static List<(uint, uint)> Load(string file)
    {
        var list = new List<(uint, uint)>();
        try
        {
            if (File.Exists(file))
                foreach (var line in File.ReadAllLines(file))
                    if (line.Split(',') is [var item, var places] && uint.TryParse(item, out var a) && uint.TryParse(places, out var b)) list.Add((a, b));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { list.Clear(); }
        return list;
    }

    private void ReadDresser(Catalog catalog)
    {
        var dresser = MirageManager.Instance();
        var finder = ItemFinderModule.Instance();
        // The dresser itself is only filled in after it was opened; the item search remembers it between sessions.
        var live = dresser != null && dresser->PrismBoxLoaded && dresser->PrismBoxItemIds.IndexOfAnyExcept(0u) >= 0;
        var game = finder != null && finder->GlamourDresserItemIds.IndexOfAnyExcept(0u) >= 0;
        KnowsDresser = live || remembered.Count > 0 || game;
        DresserItems = 0;
        if (!KnowsDresser) return;
        if (!live && remembered.Count > 0)
        {
            DresserItems = remembered.Count;
            foreach (var (item, places) in remembered)
            {
                stored.Add(item);
                if (!catalog.OutfitsById.TryGetValue(item, out var set)) continue;
                foreach (var (place, piece) in set.Pieces)
                    if ((places & 1u << place) != 0) stored.Add(piece.Id);
            }
            return;
        }
        var ids = live ? dresser->PrismBoxItemIds : finder->GlamourDresserItemIds;
        for (var i = 0; i < ids.Length; i++)
        {
            var id = ids[i] % HighQuality;
            if (id == 0) continue;
            DresserItems++;
            stored.Add(id);
            if (!catalog.OutfitsById.TryGetValue(id, out var outfit)) continue;
            foreach (var (place, piece) in outfit.Pieces)
            {
                // In the remembered list a set bit means that the piece is missing.
                var has = live ? dresser->IsSetSlotUnlocked((uint)i, place) : (finder->GlamourDresserItemSetUnlockBits[i] & 1 << place) == 0;
                if (has) stored.Add(piece.Id);
            }
        }
    }

    private void ReadArmoire(Catalog catalog)
    {
        var cabinet = &UIState.Instance()->Cabinet;
        var finder = ItemFinderModule.Instance();
        var live = cabinet->IsCabinetLoaded();
        KnowsArmoire = live || finder != null;
        if (!KnowsArmoire) return;
        foreach (var piece in catalog.InArmoire)
        {
            var row = piece.Armoire;
            bool has;
            if (live) has = cabinet->IsItemInCabinet((uint)row);
            else
            {
                var bits = finder->CabinetItemUnlockBits;
                has = row >> 5 < bits.Length && (bits[row >> 5] & 1u << (row & 31)) != 0;
            }
            if (!has) continue;
            stored.Add(piece.Id);
            armoire.Add(piece.Id);
        }
    }

    private void ReadBags()
    {
        var inventory = InventoryManager.Instance();
        if (inventory != null)
            foreach (var type in Bags)
            {
                var bag = inventory->GetInventoryContainer(type);
                if (bag == null || !bag->IsLoaded) continue;
                if (type == InventoryType.EquippedItems && bag->GetInventorySlot(0) is var hand && hand != null) weapon = hand->ItemId % HighQuality;
                for (var i = 0; i < bag->Size; i++)
                {
                    var slot = bag->GetInventorySlot(i);
                    if (slot != null && slot->ItemId != 0) carried.Add(slot->ItemId % HighQuality);
                }
            }

        var finder = ItemFinderModule.Instance();
        if (finder == null) return;
        Take(finder->SaddleBagItemIds);
        Take(finder->PremiumSaddleBagItemIds);
        Retainers = 0;
        foreach (var retainer in finder->RetainerInventories)
        {
            var bags = retainer.Item2.Value;
            if (bags == null) continue;
            Retainers++;
            Take(bags->EquippedItemIds);
            Take(bags->ItemIds);
        }
    }

    private void Take(Span<uint> ids)
    {
        foreach (var id in ids)
            if (id != 0) carried.Add(id % HighQuality);
    }
}
