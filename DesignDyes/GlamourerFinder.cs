using System;
using System.Collections;
using System.Reflection;
using Dalamud.Plugin;

namespace DesignDyes;

/// <summary>
/// Finds the running Glamourer through Dalamud and connects to it, and lets go of it as soon as it's reloaded, updated or
/// switched off, so that an old copy is never used.
/// </summary>
public sealed class GlamourerFinder
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private object? instance;
    private DateTime nextLook;

    public GlamourerLink? Link { get; private set; }
    /// <summary>Why there's no connection; empty while Glamourer just isn't running.</summary>
    public string Problem { get; private set; } = string.Empty;

    public void Drop()
    {
        instance = null;
        Link = null;
        Problem = string.Empty;
        nextLook = default;
    }

    public void Update()
    {
        if (DateTime.UtcNow < nextLook) return;
        nextLook = DateTime.UtcNow.AddSeconds(1);
        try
        {
            var running = FindInstance();
            if (ReferenceEquals(running, instance)) return;
            Drop();
            nextLook = DateTime.UtcNow.AddSeconds(1);
            if (running == null) return;

            var services = running.GetType().GetField("_services", Any)?.GetValue(running);
            var provider = services?.GetType().GetProperty("Provider", Any)?.GetValue(services) as IServiceProvider;
            if (provider == null) return; // still starting

            instance = running;
            Link = new GlamourerLink(running.GetType().Assembly,
                t => provider.GetService(t) ?? throw new MissingMemberException($"Glamourer doesn't run a {t.Name}"),
                path => Svc.Data.GetFile(path)?.Data);
            Svc.Log.Information($"[dyes] Connected to Glamourer {Link.Assembly.GetName().Version}");
        }
        catch (Exception ex)
        {
            Link = null;
            Problem = (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message;
            Svc.Log.Error(ex, "[dyes] Could not connect to Glamourer");
        }
    }

    private static object? FindInstance()
    {
        var dalamud = typeof(IDalamudPluginInterface).Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!;
        var manager = dalamud.GetType("Dalamud.Service`1", true)!.MakeGenericType(managerType).GetMethod("Get", Any)!.Invoke(null, null)!;
        foreach (var plugin in (IEnumerable)managerType.GetProperty("InstalledPlugins", Any)!.GetValue(manager)!)
        {
            var type = plugin.GetType();
            if (type.GetProperty("InternalName", Any)?.GetValue(plugin) as string != "Glamourer") continue;
            if (type.GetProperty("IsLoaded", Any)?.GetValue(plugin) is not true) continue;
            for (var t = type; t != null; t = t.BaseType)
                if (t.GetField("instance", Any | BindingFlags.DeclaredOnly) is { } f)
                    return f.GetValue(plugin);
        }
        return null;
    }
}
