using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ClassJob = Lumina.Excel.Sheets.ClassJob;

namespace PookziMenu;

/// <summary>The job we are on.</summary>
internal static unsafe class Player
{
    /// <summary>
    /// Current ClassJob row id and *effective* level, or false when not logged in.
    /// While level synced (duties, FATEs, Echo), this is the synced level shown above your head.
    /// </summary>
    public static bool TryGet(out uint jobId, out uint level)
    {
        jobId = 0;
        level = 0;
        if (!Svc.ClientState.IsLoggedIn) return false;
        var ps = PlayerState.Instance();
        if (ps == null) return false;
        jobId = ps->CurrentClassJobId;
        level = (uint)ps->CurrentLevel;

        var player = Control.GetLocalPlayer();
        if (player != null)
        {
            var synced = ((Character*)player)->CharacterData.Level;
            if (synced > 0) level = synced;
        }

        return jobId != 0 && level != 0;
    }

    /// <summary>Your real (unsynced) level on a job, ignoring any level sync. 0 if unknown.</summary>
    public static uint RealLevel(uint jobId)
    {
        var ps = PlayerState.Instance();
        if (ps == null) return 0;
        var row = Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(jobId);
        if (row == null) return 0;
        var index = row.Value.ExpArrayIndex;
        if (index < 0 || index >= ps->ClassJobLevels.Length) return 0;
        return (uint)ps->ClassJobLevels[index];
    }
}
