using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PookziCollections;

public sealed class Configuration
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };
    private static string FilePath => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "settings.json");

    public float Size = 1f;
    public int Tab;
    /// <summary>Starred things, by page.</summary>
    public Dictionary<string, HashSet<uint>> Stars = new();
    public bool UseSite = true;
    public List<PlatePlan> Plates = new();
    /// <summary>The plate that is open, or -1.</summary>
    public int Plate = -1;
    /// <summary>Show changes to a plate in the fitting room right away.</summary>
    public bool PlateTryOn = true;

    public bool IsStarred(string page, uint id) => Stars.TryGetValue(page, out var set) && set.Contains(id);

    public void ToggleStar(string page, uint id)
    {
        if (!Stars.TryGetValue(page, out var set)) Stars[page] = set = new HashSet<uint>();
        if (!set.Remove(id)) set.Add(id);
    }

    public static Configuration Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Configuration>(File.ReadAllText(FilePath), Json) ?? new Configuration();
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "The settings couldn't be read, so they start again");
            // Kept beside the new ones, because it has the plates in it.
            try { File.Copy(FilePath, FilePath + ".old", true); }
            catch (IOException) { }
        }
        return new Configuration();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json)); }
        catch (Exception ex) { Svc.Log.Error(ex, "The settings couldn't be saved"); }
    }
}
