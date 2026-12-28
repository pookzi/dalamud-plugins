using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Dalamud.Game.Command;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace PookziAutoSorter.Suite;

/// <summary>Shared things the host hands to every module.</summary>
public sealed class ModuleHost
{
    public required WindowSystem Windows { get; init; }
    public required Action<IModule> OpenSettings { get; init; }
}

/// <summary>
/// Base class for modules. It gives you:
///  - a strongly typed <see cref="Config"/>, saved to its own JSON file per module
///  - <see cref="AddWindow{T}"/> and <see cref="AddCommand"/>, which are cleaned up automatically on disable
/// </summary>
public abstract class Module<TConfig> : IModule where TConfig : class, new()
{
    private static readonly JsonSerializerOptions JsonOptions = new() { IncludeFields = true, WriteIndented = true };

    private readonly List<Window> windows = new();
    private readonly List<string> commands = new();

    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }
    public virtual FontAwesomeIcon Icon => FontAwesomeIcon.PuzzlePiece;
    public virtual bool DefaultEnabled => true;
    public virtual bool Testing => false;

    protected ModuleHost Host { get; private set; } = null!;
    public TConfig Config { get; private set; } = new();

    private string ConfigPath => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), $"{Id}.json");

    public void Initialize(ModuleHost host)
    {
        Host = host;
        Config = LoadConfig();
    }

    public void Enable() => OnEnable();

    public void Disable()
    {
        try { OnDisable(); }
        finally
        {
            foreach (var w in windows) Host.Windows.RemoveWindow(w);
            windows.Clear();
            foreach (var c in commands) Svc.Commands.RemoveHandler(c);
            commands.Clear();
        }
    }

    /// <summary>Set up windows, hooks and events here.</summary>
    protected abstract void OnEnable();

    /// <summary>Tear down anything not registered through AddWindow/AddCommand.</summary>
    protected virtual void OnDisable() { }

    public abstract void DrawSettings();
    public virtual void OnCommand(string args) => Host.OpenSettings(this);
    public virtual void OnSuiteWindowClosed() { }
    public virtual void Dispose() { }

    protected T AddWindow<T>(T window) where T : Window
    {
        Host.Windows.AddWindow(window);
        windows.Add(window);
        return window;
    }

    /// <summary>Registers an extra shortcut command (like /cdm) that's removed when the module is disabled. Not listed = an older name that still works.</summary>
    protected void AddCommand(string command, string help, Action<string> handler, bool listed = true)
    {
        Svc.Commands.AddHandler(command, new CommandInfo((_, args) => handler(args)) { HelpMessage = help, ShowInHelp = listed });
        commands.Add(command);
    }

    public void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Config, JsonOptions));
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, $"[{Id}] Failed to save config");
        }
    }

    private TConfig LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath))
                return JsonSerializer.Deserialize<TConfig>(File.ReadAllText(ConfigPath), JsonOptions) ?? new TConfig();
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, $"[{Id}] Failed to load config, using defaults");
        }
        return new TConfig();
    }
}
