using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Ipc;

namespace PookziAutoSorter.AutoSorter;

/// <summary>The folders in Penumbra's mod list. The names and types match Penumbra.Api 5.</summary>
internal sealed class PenumbraList
{
    private const int Success = 0;

    private readonly ICallGateSubscriber<string> modDirectory = Svc.PluginInterface.GetIpcSubscriber<string>("Penumbra.GetModDirectory");
    private readonly ICallGateSubscriber<Dictionary<string, string>> modList =
        Svc.PluginInterface.GetIpcSubscriber<Dictionary<string, string>>("Penumbra.GetModList");
    private readonly ICallGateSubscriber<string, string, (int, string, bool, bool)> getPath =
        Svc.PluginInterface.GetIpcSubscriber<string, string, (int, string, bool, bool)>("Penumbra.GetModPath.V5");
    private readonly ICallGateSubscriber<string, string, string, int> setPath =
        Svc.PluginInterface.GetIpcSubscriber<string, string, string, int>("Penumbra.SetModPath.V5");
    private readonly ICallGateSubscriber<string, object?> added = Svc.PluginInterface.GetIpcSubscriber<string, object?>("Penumbra.ModAdded");

    /// <summary>Penumbra calls this with the folder name on the disk, right when a mod was imported.</summary>
    public void OnAdded(Action<string> action) => added.Subscribe(action);
    public void StopOnAdded(Action<string> action) => added.Unsubscribe(action);

    /// <summary>Where the mods are on the disk. Fails when Penumbra isn't running.</summary>
    public string Root() => modDirectory.InvokeFunc();

    public List<string> AllMods() => modList.InvokeFunc().Keys.ToList();

    /// <summary>The mod's place in the list, such as Outfits/Wool Coat, or null when the mod is gone.</summary>
    public string? PathOf(string mod)
    {
        var (result, path, _, _) = getPath.InvokeFunc(mod, string.Empty);
        return result == Success ? path : null;
    }

    /// <summary>Puts a mod back to exactly where it was. Returns false when something else is there now.</summary>
    public bool PutBack(string mod, string path) => setPath.InvokeFunc(mod, string.Empty, path) == Success;

    /// <summary>Puts a mod into a folder under its own name. Returns the new place, or null when that didn't work.</summary>
    public string? MoveTo(string mod, string folder)
    {
        if (PathOf(mod) is not { } path) return null;
        var name = path[(path.LastIndexOf('/') + 1)..];
        // Two entries can't have the same name in one folder. Penumbra itself also puts a number behind the newer one.
        var plain = DuplicateNumber(name) is { } at ? name[..at] : name;
        for (var number = 1; number < 200; number++)
        {
            var newName = number == 1 ? plain : $"{plain} ({number})";
            var target = folder.Length > 0 ? $"{folder}/{newName}" : newName;
            if (setPath.InvokeFunc(mod, string.Empty, target) == Success) return target;
        }
        return null;
    }

    /// <summary>Where the " (2)" begins, or null when the name has none.</summary>
    private static int? DuplicateNumber(string name)
    {
        var at = name.LastIndexOf(" (", StringComparison.Ordinal);
        return at > 0 && name.EndsWith(')') && uint.TryParse(name.AsSpan(at + 2, name.Length - at - 3), out _) ? at : null;
    }
}
