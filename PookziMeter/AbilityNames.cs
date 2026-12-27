using System.Collections.Generic;
using ActionSheet = Lumina.Excel.Sheets.Action;
using StatusSheet = Lumina.Excel.Sheets.Status;

namespace PookziMeter;

/// <summary>Name and icon of what a person did, from the game's own data.</summary>
internal static class AbilityNames
{
    private static readonly Dictionary<uint, (string Name, uint Icon)> Known = new();

    public static (string Name, uint Icon) Describe(uint key, bool healing)
    {
        if (key == AbilityTally.Reflected) return ("Reflected", 0);
        // The same status can be asked for on both meters, so the ending is added afterwards.
        if (!Known.TryGetValue(key, out var known))
        {
            if ((key & AbilityTally.OverTime) != 0)
            {
                var row = Svc.Data.GetExcelSheet<StatusSheet>().GetRowOrDefault(key & ~AbilityTally.OverTime);
                known = (row?.Name.ExtractText() ?? "", row?.Icon ?? 0);
                if (known.Name.Length == 0) known.Name = "Over time";
            }
            else
            {
                var row = Svc.Data.GetExcelSheet<ActionSheet>().GetRowOrDefault(key);
                known = (row?.Name.ExtractText() ?? "", row?.Icon ?? 0);
                if (known.Name.Length == 0) known.Name = $"Unknown {key}";
                // English names of auto-attacks are in lower case.
                else if (char.IsLower(known.Name[0])) known.Name = char.ToUpper(known.Name[0]) + known.Name[1..];
            }
            Known[key] = known;
        }
        return (key & AbilityTally.OverTime) == 0 ? known : (known.Name + (healing ? " (HoT)" : " (DoT)"), known.Icon);
    }
}
