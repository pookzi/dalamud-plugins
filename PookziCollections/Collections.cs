using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace PookziCollections;

/// <summary>A collections window like WoW's: mounts, minions, emotes and glamour, with where everything comes from.</summary>
public sealed class Collections : IDisposable
{
    private const long LookEveryMs = 2000;

    private readonly Owned owned = new(id => Svc.Data.GetExcelSheet<MirageStoreSetItem>().HasRow(id),
        id => Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(id)?.ItemUICategory.RowId ?? 0);
    private readonly Queue<(uint Item, bool? Keep, byte Dye1, byte Dye2)> toTryOn = new();
    private CollectionsWindow? window;
    private CreaturePage[] creatures = Array.Empty<CreaturePage>();
    private WardrobePage? wardrobe;
    private OutfitPage? outfits;
    private PlatePage? plates;
    private readonly PlateFiller filler = new();
    private CancellationTokenSource? stop;
    private Task<Catalog>? building;
    private Catalog? catalog;
    private string failed = "";
    private long nextLook, nextTryOn;
    private long nextRemember;

    public Configuration Config { get; }
    public CollectionsWindow Window => window!;

    public Collections(Configuration config)
    {
        Config = config;
        Fonts.Load();
        creatures = new[]
        {
            new CreaturePage("mounts", "Mounts", "Mount", Config, SaveConfig, Owned.HasMount, id => Use(ActionType.Mount, id)),
            new CreaturePage("minions", "Minions", "Summon", Config, SaveConfig, Owned.HasMinion, id => Use(ActionType.Companion, id)),
            new CreaturePage("emotes", "Emotes", "Do it", Config, SaveConfig, Owned.HasEmote, DoEmote),
        };
        wardrobe = new WardrobePage(Config, SaveConfig, owned, id => toTryOn.Enqueue((id, null, 0, 0)));
        outfits = new OutfitPage(Config, SaveConfig, owned, TryOnTogether, piece => window!.ShowLook(piece), MakePlate);
        plates = new PlatePage(Config, SaveConfig, owned, new PlateTools
        {
            TryOn = TryPlate,
            Worn = () => PlateFiller.Worn(catalog!),
            OpenPlate = () => PlateFiller.Ready() ? PlateFiller.OpenPlate() : 0,
            Fill = plan => filler.Start(plan, catalog!, catalog!.Dyes),
            Result = () => (filler.Busy ? "Filling the plate…" : filler.Result, filler.Good),
            Forget = filler.Clear,
            ForMyJob = ForMyJob,
            CountDye = PlateFiller.CountDye,
        });
        window = new CollectionsWindow(Config, SaveConfig, NotReady, creatures, wardrobe, outfits, plates, OpenPlates);
        Svc.Framework.Update += OnUpdate;
    }

    private void SaveConfig() => Config.Save();

    public void Dispose()
    {
        Svc.Framework.Update -= OnUpdate;
        stop?.Cancel();
        stop?.Dispose();
        stop = null;
        building = null;
        catalog = null;
        toTryOn.Clear();
        window = null;
        Fonts.Unload();
    }

    public void Open(string args)
    {
        if (window == null) return;
        var tab = args.Trim().ToLowerInvariant() switch { "mounts" => 0, "minions" => 1, "emotes" => 2, "glamour" or "looks" => 3, _ => -1 };
        if (tab >= 0) window.OpenTab(tab);
        else window.Toggle();
    }

    // ---- Reading the game's lists ----

    private string? NotReady()
    {
        if (failed.Length > 0) return $"This didn't work: {failed}";
        return catalog == null ? "Reading everything there is to collect…" : null;
    }

    private void Start()
    {
        stop = new CancellationTokenSource();
        var token = stop.Token;
        var drops = Path.Combine(Path.GetDirectoryName(Svc.PluginInterface.AssemblyLocation.FullName)!, "Media", "item-sources.csv");
        var folder = Svc.PluginInterface.GetPluginConfigDirectory();
        var excel = Svc.Data.Excel;
        var useSite = Config.UseSite;
        building = Task.Run(async () =>
        {
            var lists = new[] { "mounts", "minions", "emotes" };
            var site = lists.Select(l => useSite ? CollectSite.Get(l, folder, token) : Task.FromResult<Dictionary<uint, CollectSite.Entry>?>(null)).ToArray();
            var made = CatalogBuilder.Build(excel, new SourceFinder(excel, drops));
            var found = await Task.WhenAll(site).ConfigureAwait(false);
            foreach (var (creatureList, entries) in new[] { made.Mounts, made.Minions, made.Emotes }.Zip(found)) CollectSite.Apply(creatureList, entries);
            return made;
        }, token);
    }

    private unsafe void OnUpdate(IFramework framework)
    {
        if (Svc.ClientState.IsLoggedIn && Environment.TickCount64 >= nextRemember)
        {
            nextRemember = Environment.TickCount64 + LookEveryMs;
            owned.Remember(Svc.PluginInterface.GetPluginConfigDirectory());
        }
        if (window is not { IsOpen: true } || !Svc.ClientState.IsLoggedIn)
        {
            toTryOn.Clear();
            return;
        }
        if (building == null) Start();
        if (building is { IsCompleted: true } && catalog == null && failed.Length == 0) Finish();
        var now = Environment.TickCount64;
        if (catalog != null && now >= nextLook)
        {
            nextLook = now + LookEveryMs;
            owned.Refresh(catalog);
        }
        // One piece at a time; the fitting room drops pieces that come too fast.
        if (now >= nextTryOn && toTryOn.TryDequeue(out var next))
        {
            nextTryOn = now + 120;
            var room = AgentTryon.Instance();
            if (room != null && next.Keep is { } keep) room->SaveDeleteOutfit = keep;
            AgentTryon.TryOn(0, next.Item, next.Dye1, next.Dye2);
        }
        filler.Update();
    }

    private void Finish()
    {
        if (building!.IsFaulted || building.IsCanceled)
        {
            failed = building.Exception?.GetBaseException().Message ?? "stopped";
            Svc.Log.Error(building.Exception, "Reading the lists failed");
            return;
        }
        catalog = building.Result;
        creatures[0].Fill(catalog.Mounts);
        creatures[1].Fill(catalog.Minions);
        creatures[2].Fill(catalog.Emotes);
        owned.Refresh(catalog);
        wardrobe!.Fill(catalog);
        outfits!.Fill(catalog.Outfits);
        plates!.Fill(catalog);
    }

    // ---- Doing things ----

    private static unsafe void Use(ActionType type, uint id) => Svc.Framework.RunOnFrameworkThread(() => { ActionManager.Instance()->UseAction(type, id); });

    private static unsafe void DoEmote(uint id) => Svc.Framework.RunOnFrameworkThread(() =>
    {
        var agent = AgentEmote.Instance();
        if (agent != null && agent->CanUseEmote((ushort)id)) agent->ExecuteEmote((ushort)id);
    });

    /// <summary>
    /// The fitting room only keeps what is already on while its "Save Outfit" is on. So the first piece goes on without it, which
    /// takes off what was tried before, and the others with it. It stays on, as if you had clicked it yourself.
    /// </summary>
    private void TryOnTogether(IEnumerable<uint> items)
    {
        toTryOn.Clear();
        foreach (var item in items) toTryOn.Enqueue((item, toTryOn.Count > 0, 0, 0));
    }

    private void TryPlate(IEnumerable<(uint Item, uint Dye1, uint Dye2)> items, bool fresh)
    {
        if (fresh) toTryOn.Clear();
        foreach (var (item, dye1, dye2) in items) toTryOn.Enqueue((item, !fresh || toTryOn.Count > 0, (byte)dye1, (byte)dye2));
    }

    private void MakePlate(Outfit outfit)
    {
        var plan = new PlatePlan { Name = outfit.Name };
        foreach (var (slot, looks) in catalog!.Looks)
            foreach (var (_, piece) in outfit.Pieces)
                if (looks.Any(l => l.Pieces.Contains(piece))) plan.Add(slot, piece.Id);
        window!.MakePlate(plan);
    }

    private readonly Dictionary<(uint Jobs, byte Job), bool> wearable = new();

    /// <summary>Reads the game's table of which jobs can wear something: a column for every job, named after it.</summary>
    private unsafe bool ForMyJob(Piece piece)
    {
        var job = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance()->CurrentClassJobId;
        if (piece.Jobs == 0) return true;
        if (wearable.TryGetValue((piece.Jobs, job), out var can)) return can;
        var column = Svc.Data.GetExcelSheet<ClassJob>(Dalamud.Game.ClientLanguage.English).GetRowOrDefault(job)?.Abbreviation.ExtractText() ?? "";
        object? row = Svc.Data.GetExcelSheet<ClassJobCategory>().GetRowOrDefault(piece.Jobs);
        return wearable[(piece.Jobs, job)] = row == null || typeof(ClassJobCategory).GetProperty(column)?.GetValue(row) is not false;
    }

    /// <summary>The same as the button in the character window, and only where the game allows it.</summary>
    private static unsafe void OpenPlates() => Svc.Framework.RunOnFrameworkThread(() =>
    {
        if (!UIGlobals.CanApplyGlamourPlates())
        {
            Svc.Chat.PrintError("Glamour plates only work in cities, residential areas and sanctuaries.");
            return;
        }
        var agent = AgentMiragePrismMiragePlate.Instance();
        if (agent != null) agent->AgentInterface.Show();
    });

    public void DrawSettings()
    {
        if (ImGui.Button("Open collections")) window!.IsOpen = true;
        ImGui.SameLine();
        ImGui.TextDisabled("or type /pookzicollections");
        ImGui.Spacing();
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Size", ref Config.Size, 0.6f, 1.4f, "%.2f")) SaveConfig();
        if (ImGui.Checkbox("Get sources for mounts, minions and emotes from ffxivcollect.com", ref Config.UseSite)) SaveConfig();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Downloads their public lists once a week. Nothing about you is sent.\nTurn the plugin off and on after changing this.");
        if (window?.Error is { } error) ImGui.TextWrapped($"Something went wrong while drawing: {error.Message}");
        ImGui.Spacing();
        ImGui.TextWrapped("Sources of mounts, minions and emotes: FFXIV Collect. Drops of gear: LuminaSupplemental by Critical-Impact.");
    }
}
