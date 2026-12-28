using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Plugin;

namespace PookziAutoSorter.AutoSorter;

/// <summary>
/// Gives folders in Penumbra's mod list a color. Penumbra has this itself (right-click a folder), and saves and shows the
/// colors, but offers no official way for other plugins to set them. So this calls the same methods as that menu.
/// </summary>
internal static class FolderPainter
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const string ListType = "Penumbra.Mods.Manager.ModFileSystem";

    /// <summary>Colors the folders that exist, and all folders inside them. A color of null gives them Penumbra's own color again.</summary>
    /// <returns>How many folders have the color now.</returns>
    public static int Paint(IReadOnlyDictionary<string, Vector4?> colors) => Paint(ModList(), colors);

    /// <summary>All folders in the order of the list, each right before the ones inside it, with the color it has now.</summary>
    public static List<(string Path, Vector3? Color)> All() => All(ModList());

    private static object ModList()
    {
        var penumbra = FindPenumbra() ?? throw new InvalidOperationException("Penumbra isn't running");
        var type = penumbra.GetType().Assembly.GetType(ListType) ?? throw new MissingMemberException($"Penumbra has no {ListType}");
        return ServicesOf(penumbra)?.GetService(type) ?? throw new MissingMemberException("Penumbra's mod list can't be found");
    }

    internal static List<(string Path, Vector3? Color)> All(object list) => Folders(Root(list)).Select(f => (f.Path, ColorOf(f.Folder))).ToList();

    internal static int Paint(object list, IReadOnlyDictionary<string, Vector4?> colors)
    {
        var type = list.GetType();
        MethodInfo[] setters =
        [
            Method(type, "ChangeFolderExpandedColor"), Method(type, "ChangeFolderCollapsedColor"), Method(type, "ChangeFolderLineColor"),
        ];
        var colorType = setters[0].GetParameters()[1].ParameterType;
        var fromNumber = colorType.GetMethod("op_Implicit", Any, [typeof(uint?)]) ?? throw new MissingMemberException("Penumbra's colors work differently now");

        var painted = 0;
        foreach (var (folder, at) in Folders(Root(list)).ToList())
        {
            // The nearest folder around it decides, so that folders inside others can have a color of their own.
            if (colors.Keys.Where(path => IsIn(at, path)).MaxBy(path => path.Length) is not { } nearest) continue;
            // No number is no color of its own.
            var value = fromNumber.Invoke(null, [colors[nearest] is { } c ? Number(c) : null]);
            foreach (var setter in setters) setter.Invoke(list, [folder, value]);
            painted++;
        }
        return painted;
    }

    private static object Root(object list) =>
        list.GetType().GetProperty("Root", Any)?.GetValue(list) ?? throw new MissingMemberException("Penumbra's mod list has no beginning");

    /// <summary>Null when the folder has Penumbra's own color.</summary>
    private static Vector3? ColorOf(object folder)
    {
        // A number inside a color inside a setting.
        var color = Inside(Inside(Property(folder, "ExpandedColor")));
        return color is uint c ? new Vector3(c & 255, (c >> 8) & 255, (c >> 16) & 255) / 255f : null;

        static object? Inside(object? value)
        {
            if (value == null) return null;
            var type = value.GetType();
            if (type.GetProperty("Color", Any) is { } property) return property.GetValue(value);
            return (type.GetField("Color", Any) ?? throw new MissingMemberException("Penumbra's colors work differently now")).GetValue(value);
        }
    }

    /// <summary>The way ImGui writes colors: transparency, blue, green, red.</summary>
    private static uint Number(Vector4 color)
    {
        static uint Part(float value) => (uint)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
        return (Part(color.W) << 24) | (Part(color.Z) << 16) | (Part(color.Y) << 8) | Part(color.X);
    }

    public static bool IsIn(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (path.Length == folder.Length || path[folder.Length] == '/');

    private static IEnumerable<(object Folder, string Path)> Folders(object folder)
    {
        var children = ((IEnumerable)Property(folder, "Children")).Cast<object>()
            .Where(c => Interface(c, "IFileSystemFolder") != null)
            .Select(c => (Folder: c, Path: (string)Property(c, "FullPath")))
            .OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var (child, path) in children)
        {
            yield return (child, path);
            foreach (var inside in Folders(child)) yield return inside;
        }
    }

    /// <summary>These are only public through what the folder promises to have, not on the folder's own type.</summary>
    private static object Property(object node, string name)
    {
        foreach (var part in node.GetType().GetInterfaces())
            if (part.Name.StartsWith("IFileSystem") && part.GetProperty(name) is { } property)
                return property.GetValue(node) ?? throw new MissingMemberException($"A folder without {name}");
        throw new MissingMemberException($"Penumbra's folders have no {name}");
    }

    private static Type? Interface(object node, string name) => node.GetType().GetInterfaces().FirstOrDefault(i => i.Name == name);

    private static MethodInfo Method(Type type, string name)
    {
        var method = type.GetMethod(name, Any) ?? throw new MissingMemberException($"Penumbra's mod list has no {name}");
        return method.GetParameters().Length == 2 ? method : throw new MissingMemberException($"{name} works differently now");
    }

    private static IServiceProvider? ServicesOf(object penumbra)
    {
        var services = penumbra.GetType().GetField("_services", Any)?.GetValue(penumbra);
        if (services == null && penumbra.GetType().GetField("_loader", Any)?.GetValue(penumbra) is { } loader)
            services = loader.GetType().GetProperty("Services", Any)?.GetValue(loader); // Penumbra versions after 1.7.2.1
        return services?.GetType().GetProperty("Provider", Any)?.GetValue(services) as IServiceProvider;
    }

    private static object? FindPenumbra()
    {
        var dalamud = typeof(IDalamudPluginInterface).Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!;
        var manager = dalamud.GetType("Dalamud.Service`1", true)!.MakeGenericType(managerType).GetMethod("Get", Any)!.Invoke(null, null)!;
        foreach (var plugin in (IEnumerable)managerType.GetProperty("InstalledPlugins", Any)!.GetValue(manager)!)
        {
            var type = plugin.GetType();
            if (type.GetProperty("InternalName", Any)?.GetValue(plugin) as string != "Penumbra") continue;
            if (type.GetProperty("IsLoaded", Any)?.GetValue(plugin) is not true) continue;
            for (var t = type; t != null; t = t.BaseType)
                if (t.GetField("instance", Any | BindingFlags.DeclaredOnly) is { } f)
                    return f.GetValue(plugin);
        }
        return null;
    }
}
