using System;
using System.Collections.Generic;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using DutyRow = Lumina.Excel.Sheets.ContentFinderCondition;

namespace PookziMenu;

/// <summary>Which duties are high-end (Extreme, Savage, Ultimate and the like), for the reminders.</summary>
internal static class HardDuties
{
    /// <summary>The game's own high-end mark is only on the newest duties, so the others are known by their English name.</summary>
    private static readonly string[] HardNames =
        { "(Savage)", "(Extreme)", "(Ultimate)", "(Unreal)", "(Chaotic)", "(Quantum)", "Minstrel's Ballad", "Another " };

    private static readonly Dictionary<uint, (bool Hard, bool Old)> Seen = new();
    private static uint maxLevel;

    /// <summary>The highest level any duty asks for.</summary>
    public static uint MaxLevel
    {
        get
        {
            if (maxLevel == 0)
                foreach (var r in Svc.Data.GetExcelSheet<DutyRow>(ClientLanguage.English)) maxLevel = Math.Max(maxLevel, r.ClassJobLevelRequired);
            return maxLevel;
        }
    }

    /// <summary>The high-end duty we are in, or 0. With oldToo also those below the highest level.</summary>
    public static unsafe uint Current(bool oldToo)
    {
        if (!Svc.Condition[ConditionFlag.BoundByDuty]) return 0;
        var game = GameMain.Instance();
        if (game == null) return 0;
        uint id = game->CurrentContentFinderConditionId;
        if (id == 0) return 0;
        if (!Seen.TryGetValue(id, out var duty)) Seen[id] = duty = Look(id);
        return duty.Hard && (!duty.Old || oldToo) ? id : 0;
    }

    private static (bool Hard, bool Old) Look(uint id)
    {
        if (Svc.Data.GetExcelSheet<DutyRow>(ClientLanguage.English).GetRowOrDefault(id) is not { } row) return (false, false);
        if (row.HighEndDuty) return (true, false);
        var name = row.Name.ExtractText();
        return (Array.Exists(HardNames, n => name.Contains(n, StringComparison.OrdinalIgnoreCase)), row.ClassJobLevelRequired < MaxLevel);
    }
}
