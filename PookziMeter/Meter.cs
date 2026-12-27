using System;
using System.Collections.Generic;
using Dalamud.Game;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;

namespace PookziMeter;

/// <summary>Everything the meter is made of, ready to be put in a window system.</summary>
internal sealed class Meter : IDisposable
{
    private readonly MeterData data = new();
    private readonly ActFeed act;
    private readonly OwnStyle style;

    public IReadOnlyList<Window> Lists { get; }
    public SettingsWindow Settings { get; }

    public Meter(Configuration config, System.Action? options = null)
    {
        Theme.UserScale = config.Scale;
        Theme.JobColors = config.JobColors;

        var jobs = Jobs();
        act = new ActFeed(name => jobs.GetValueOrDefault(name));
        style = new OwnStyle(config);
        var damage = new MeterFrame(config, data, act, false, new Placement(1, -320f, -380f));
        var healing = new MeterFrame(config, data, act, true, new Placement(1, -114f, -380f));
        damage.Partner = healing;
        healing.Partner = damage;
        Lists = [damage, healing];
        Settings = new SettingsWindow(config, data, act, style, damage, healing);
        damage.Options = healing.Options = options ?? Settings.Toggle;

        try
        {
            data.Start();
            style.Load();
        }
        catch
        {
            data.Dispose();
            style.Dispose();
            throw;
        }
        if (config.UseAct) act.Start(config.ActPort);
    }

    public void Dispose()
    {
        act.Dispose();
        data.Dispose();
        style.Dispose();
    }

    /// <summary>ACT names a job by its English short name, such as "Blm".</summary>
    private static Dictionary<string, uint> Jobs()
    {
        var jobs = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Svc.Data.GetExcelSheet<ClassJob>(ClientLanguage.English))
        {
            var name = row.Abbreviation.ExtractText();
            if (row.RowId != 0 && name.Length > 0) jobs[name] = row.RowId;
        }
        return jobs;
    }
}
