using System.Numerics;
using Dalamud.Game.ClientState.Conditions;

namespace PookziMenu;

/// <summary>A small warning box in the middle of the screen. It stays away in cutscenes and when the game's UI is hidden.</summary>
internal abstract class ReminderFrame : HudFrame
{
    protected static readonly Vector4 Warning = new(1f, 0.45f, 0.2f, 1f);

    protected ReminderFrame(Configuration config, string id, string label, Placement place) : base(config, id, label, place) { }

    public override Vector2 Units => new(300f, 52f);

    protected override bool ScreenReady =>
        base.ScreenReady && !Svc.GameGui.GameUiHidden && !Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent] &&
        !Svc.Condition[ConditionFlag.WatchingCutscene] && !Svc.Condition[ConditionFlag.WatchingCutscene78];
}
