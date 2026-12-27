using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Windowing;

namespace PookziMenu;

/// <summary>A fixed-size HUD frame placed in units, never outside the screen. Subclasses only draw.</summary>
internal abstract class HudFrame : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing |
        ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus |
        ImGuiWindowFlags.NoMove;

    protected Configuration Config { get; }
    public string FrameId { get; }
    public virtual string Label { get; }
    private readonly Placement defaultPlace;
    private bool dragging;
    private long retryAt;

    protected HudFrame(Configuration config, string id, string label, Placement defaultPlace)
        : base($"{label}###pookzi_menu_{id}", BaseFlags)
    {
        Config = config;
        FrameId = id;
        Label = label;
        this.defaultPlace = defaultPlace;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
        ForceMainWindow = true;
    }

    /// <summary>True after an error until the frame draws again.</summary>
    public bool Failed { get; private set; }
    /// <summary>The newest error, for the settings window.</summary>
    public string? LastError { get; private set; }

    /// <summary>Hides the frame for five seconds.</summary>
    protected void Fail(Exception ex)
    {
        retryAt = Environment.TickCount64 + 5000;
        LastError = ex.ToString();
        if (Failed) return;
        Failed = true;
        Svc.Log.Error(ex, $"{FrameId} stopped, trying again every few seconds");
    }

    // Dalamud closes a focused window on the gamepad's B button; a HUD frame must never close.
    public override void PreOpenCheck() => IsOpen = true;

    /// <summary>Size in units. May change between frames.</summary>
    public abstract Vector2 Units { get; }
    /// <summary>False when the frame is switched off.</summary>
    protected virtual bool ShouldShow => true;
    /// <summary>True when the frame wants the mouse (clicks/hover). Otherwise it is click-through.</summary>
    protected virtual bool Interactive => false;
    /// <summary>Draw between min and max (pixels). Use Theme.Px for sizes. When Config.Moving is on and there is no live data, draw sample data.</summary>
    protected abstract void DrawFrame(ImDrawListPtr dl, Vector2 min, Vector2 max);

    /// <summary>True when the frame belongs in front of the game's windows; its menus still go over it.</summary>
    protected virtual bool OverWindows => false;

    protected static float Px(float units) => Theme.Px(units);

    public Placement Place => Moved ?? defaultPlace;

    /// <summary>Where the user dragged it, or null. The buttons and each reminder keep their own.</summary>
    protected virtual Placement? Moved { get => Config.Place; set => Config.Place = value; }

    /// <summary>False when nothing of ours belongs on the screen.</summary>
    protected virtual bool ScreenReady =>
        Svc.ClientState.IsLoggedIn && !Svc.ClientState.IsGPosing && !Svc.Condition[ConditionFlag.BetweenAreas] && !Svc.Condition[ConditionFlag.BetweenAreas51];

    public Vector2 CentrePx
    {
        get
        {
            var vp = ImGui.GetMainViewport();
            var p = Place;
            var x = p.EdgeX switch { < 0 => 0f, > 0 => vp.Size.X, _ => vp.Size.X * 0.5f };
            var half = Vector2.Min(Units * Theme.Scale, vp.Size) * 0.5f;
            return vp.Pos + Vector2.Clamp(new Vector2(x + Px(p.X), vp.Size.Y * 0.5f - Px(p.Y)), half, vp.Size - half);
        }
    }

    public override bool DrawConditions()
    {
        if (Environment.TickCount64 < retryAt) return false;
        // Dalamud doesn't catch errors here; they would stop the whole plugin's interface.
        try { return ScreenReady && ShouldShow; }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
    }

    public override void PreDraw()
    {
        Flags = BaseFlags;
        // A game window in front of the frame gets the mouse.
        if (!Config.Moving && (!Interactive || GameWindows.MouseOver(OverWindows))) Flags |= ImGuiWindowFlags.NoInputs;
        var size = Units * Theme.Scale;
        var min = CentrePx - size * 0.5f;
        ImGui.SetNextWindowPos(new Vector2(MathF.Round(min.X), MathF.Round(min.Y)), ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
    }

    public override void PostDraw() => ImGui.PopStyleVar(3);

    public override void Draw()
    {
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var dl = ImGui.GetWindowDrawList();
        // Shadows and text may stick out of the frame a little, so draw without the window's clip.
        var vp = ImGui.GetMainViewport();
        dl.PushClipRect(vp.Pos, vp.Pos + vp.Size, false);
        // Left to Dalamud, an error would turn the frame into an error window for good.
        try
        {
            DrawFrame(dl, min, max);
            if (!Config.Moving) GameWindows.Cut(dl, min, max, OverWindows);
            Failed = false;
        }
        catch (Exception ex) { Fail(ex); }
        finally { dl.PopClipRect(); }
        if (Config.Moving) EditOverlay(min, max);
        else dragging = false;
    }

    private void EditOverlay(Vector2 min, Vector2 max)
    {
        var fg = ImGui.GetForegroundDrawList();
        fg.AddRectFilled(min, max, Theme.Col(0.25f, 0.55f, 1f, 0.15f));
        fg.AddRect(min, max, Theme.Col(0.35f, 0.65f, 1f, 0.9f));
        Theme.Text(fg, new Vector2((min.X + max.X) * 0.5f, min.Y - Px(8)), Label, 12, new Vector4(0.75f, 0.88f, 1f, 1f), 0.5f);

        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton($"##drag_{FrameId}", Vector2.Max(max - min, Vector2.One));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 1f))
        {
            PutAt(CentrePx + ImGui.GetIO().MouseDelta);
            dragging = true;
        }
        else if (dragging)
        {
            dragging = false;
            Config.Save();
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            Moved = null;
            Config.Save();
        }
    }

    private void PutAt(Vector2 centre)
    {
        var vp = ImGui.GetMainViewport();
        var half = Vector2.Min(Units * Theme.Scale, vp.Size) * 0.5f;
        var at = Vector2.Clamp(centre - vp.Pos, half, vp.Size - half);
        var edge = Place.EdgeX;
        var x = edge switch { < 0 => 0f, > 0 => vp.Size.X, _ => vp.Size.X * 0.5f };
        Moved = new Placement(edge, (at.X - x) / Theme.Scale, (vp.Size.Y * 0.5f - at.Y) / Theme.Scale);
    }
}
