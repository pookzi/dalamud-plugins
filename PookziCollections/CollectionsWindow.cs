using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PookziCollections;

/// <summary>The window, made after WoW's collections: a metal frame, pages inside and tabs hanging from the bottom.</summary>
public sealed class CollectionsWindow : Window
{
    private const float Wide = 1000f, High = 640f, TabHigh = 34f;
    private static readonly string[] Tabs = { "Mounts", "Minions", "Emotes", "Glamour" };

    private readonly Configuration config;
    private readonly Action save, plates;
    private readonly Func<string?> notReady;
    private readonly CreaturePage[] creatures;
    private readonly WardrobePage wardrobe;
    private readonly OutfitPage outfits;
    private readonly PlatePage plans;
    private readonly Canvas c = new();
    private int part;
    private bool styled;

    public CollectionsWindow(Configuration config, Action save, Func<string?> notReady, CreaturePage[] creatures, WardrobePage wardrobe, OutfitPage outfits, PlatePage plans, Action plates)
        : base("Collections###PookziCollections_window", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoResize)
    {
        (this.config, this.save, this.notReady, this.creatures, this.wardrobe, this.outfits, this.plans, this.plates) = (config, save, notReady, creatures, wardrobe, outfits, plans, plates);
    }

    /// <summary>What went wrong while drawing, if anything.</summary>
    public Exception? Error { get; private set; }

    public void ShowLook(Piece piece)
    {
        part = 0;
        wardrobe.Show(piece);
    }

    /// <summary>Starts a glamour plate from an outfit.</summary>
    public void MakePlate(PlatePlan plan)
    {
        part = 2;
        plans.Add(plan);
    }

    public void OpenTab(int tab)
    {
        config.Tab = Math.Clamp(tab, 0, Tabs.Length - 1);
        IsOpen = true;
    }

    private float Scale()
    {
        var screen = ImGui.GetMainViewport().Size;
        // As large as in WoW on this screen, but never larger than the screen itself.
        return MathF.Min(MathF.Max(0.6f, screen.Y / 1080f * config.Size), MathF.Min(screen.X / Wide, screen.Y / (High + TabHigh)));
    }

    public override bool DrawConditions() => Svc.ClientState.IsLoggedIn && !Svc.ClientState.IsGPosing;

    public override void PreDraw()
    {
        ImGui.SetNextWindowSize(new Vector2(Wide, High + TabHigh) * Scale(), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        styled = true;
    }

    public override void PostDraw()
    {
        if (styled) ImGui.PopStyleVar(2);
        styled = false;
    }

    public override void Draw()
    {
        // The menus that open from here get their edge back.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 10));
        try
        {
            c.Begin(ImGui.GetWindowPos(), Scale());
            DrawFrame();
            if (notReady() is { } text) c.Centered(text, Wide / 2, High / 2 - 20, 18, Canvas.Soft, Wide - 80);
            else DrawPage();
            Error = null;
        }
        catch (Exception ex)
        {
            if (Error?.Message != ex.Message) Svc.Log.Error(ex, "Drawing failed");
            Error = ex;
        }
        ImGui.PopStyleVar();
    }

    private void DrawFrame()
    {
        for (var i = 0; i < Tabs.Length; i++)
        {
            var x = 26 + i * 124f;
            var on = config.Tab == i;
            if (c.Click($"##tab {i}", x, High, 118, TabHigh - 2, out var over) && !on)
            {
                config.Tab = i;
                save();
            }
            c.Shade(x, High - 6, 118, (on ? TabHigh : TabHigh - 4) + 4, on ? new(0.24f, 0.19f, 0.12f, 1f) : new(0.12f, 0.1f, 0.08f, 1f), on ? new(0.13f, 0.1f, 0.07f, 1f) : new(0.05f, 0.045f, 0.04f, 1f));
            c.Outline(x, High - 6, 118, (on ? TabHigh : TabHigh - 4) + 4, on ? Canvas.BronzeLight : Canvas.Bronze, 3f, 1.5f);
            c.Centered(Tabs[i], x + 59, High + 8, 14.5f, on || over ? Canvas.White : Canvas.Gold);
        }

        c.Fill(0, 0, Wide, High, new(0f, 0f, 0f, 1f), 5f);
        c.Shade(3, 3, Wide - 6, High - 6, new(0.17f, 0.145f, 0.115f, 1f), new(0.085f, 0.07f, 0.058f, 1f));
        c.Outline(1, 1, Wide - 2, High - 2, Canvas.Bronze, 5f, 2f);
        c.Outline(4, 4, Wide - 8, High - 8, Canvas.BronzeLight with { W = 0.55f }, 3f);
        c.Shade(5, 5, Wide - 10, 34, new(0.27f, 0.2f, 0.12f, 1f), new(0.12f, 0.09f, 0.06f, 1f));
        c.Line(5, 39, Wide - 5, 39, Canvas.Bronze, 1.5f);
        c.Centered("Collections", Wide / 2, 12, 18, Canvas.Gold);

        if (c.Click("##close", Wide - 34, 9, 24, 24, out var red)) IsOpen = false;
        c.Shade(Wide - 34, 9, 24, 24, red ? new(0.75f, 0.12f, 0.08f, 1f) : new(0.5f, 0.07f, 0.05f, 1f), new(0.24f, 0.03f, 0.02f, 1f));
        c.Outline(Wide - 34, 9, 24, 24, Canvas.BronzeLight, 2f);
        c.Line(Wide - 27, 16, Wide - 17, 26, Canvas.Gold, 2.2f);
        c.Line(Wide - 17, 16, Wide - 27, 26, Canvas.Gold, 2.2f);
    }

    private void DrawPage()
    {
        if (config.Tab < creatures.Length)
        {
            creatures[config.Tab].Draw(c);
            return;
        }
        foreach (var (name, which, x) in new[] { ("Items", 0, 16f), ("Outfits", 1, 112f), ("Plates", 2, 208f) })
        {
            if (c.Click($"##part {name}", x, 50, 90, 28, out var over)) part = which;
            var on = part == which;
            c.Shade(x, 50, 90, 28, on ? new(0.36f, 0.27f, 0.12f, 1f) : new(0.13f, 0.11f, 0.09f, 1f), on ? new(0.18f, 0.13f, 0.06f, 1f) : new(0.07f, 0.06f, 0.05f, 1f));
            c.Outline(x, 50, 90, 28, on ? Canvas.Gold : Canvas.Bronze, 2f);
            c.Centered(name, x + 45, 56, 14, on || over ? Canvas.White : Canvas.Gold);
        }
        if (c.Button("Wear a plate", Wide - 166, 50, 150, 28, true, "Opens the game's own plates.\nYou can put one on in cities, residential areas and sanctuaries.")) plates();
        if (part == 0) wardrobe.Draw(c);
        else if (part == 1) outfits.Draw(c);
        else plans.Draw(c);
    }
}
