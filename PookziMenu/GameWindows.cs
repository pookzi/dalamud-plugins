using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace PookziMenu;

/// <summary>
/// Everything a plugin draws lands on top of the game. This finds the game's open windows and menus and cuts them out
/// of the HUD frames, so a right-click menu or the character window shows in front of them.
/// </summary>
internal static unsafe class GameWindows
{
    private readonly record struct Area(Vector2 Min, Vector2 Max, bool Menu);

    private static readonly List<Area> areas = new();
    private static readonly List<Area> hits = new();
    private static readonly List<Vector4> pieces = new(), next = new();
    private static readonly List<ImDrawCmd> commands = new();
    private static int readFrame = -1;

    /// <summary>Is the mouse on a game window or menu that lies over the HUD?</summary>
    public static bool MouseOver(bool menusOnly)
    {
        Read();
        var m = ImGui.GetMousePos();
        foreach (var a in areas)
            if ((a.Menu || !menusOnly) && m.X >= a.Min.X && m.Y >= a.Min.Y && m.X < a.Max.X && m.Y < a.Max.Y) return true;
        return false;
    }

    private static void Read()
    {
        var frame = ImGui.GetFrameCount();
        if (frame == readFrame) return;
        readFrame = frame;
        areas.Clear();
        var stage = AtkStage.Instance();
        if (stage == null || stage->RaptureAtkUnitManager == null) return;
        var origin = ImGui.GetMainViewport().Pos;
        ref var list = ref stage->RaptureAtkUnitManager->AtkUnitManager.AllLoadedUnitsList;
        for (var i = 0; i < Math.Min((int)list.Count, list.Entries.Length); i++)
        {
            var addon = list.Entries[i].Value;
            // Only real windows have a frame; the parts of the game's HUD don't, or their name starts with "_".
            if (addon == null || !addon->IsVisible || addon->VisibilityFlags != 0 || addon->RootNode == null || !addon->RootNode->IsVisible()) continue;
            var window = (AtkResNode*)addon->WindowNode;
            if (window == null || !window->IsVisible()) continue;
            var name = addon->Name;
            if (name[0] == '_' || name.StartsWith("ChatLog"u8)) continue;
            var scale = addon->Scale;
            var min = origin + new Vector2(addon->X + window->X * scale, addon->Y + window->Y * scale);
            var max = min + new Vector2(window->Width, window->Height) * scale;
            // The frame's art has an empty edge around it, wider at the bottom.
            min += new Vector2(5f * scale);
            max -= new Vector2(5f * scale, 8f * scale);
            if (max.X <= min.X || max.Y <= min.Y) continue;
            areas.Add(new Area(min, max, name.StartsWith("ContextMenu"u8) || name.StartsWith("AddonContext"u8) || name.StartsWith("ContextIconMenu"u8)));
        }
    }

    /// <summary>Cuts the game's windows out of what a frame has drawn. Call when the frame is finished.</summary>
    public static void Cut(ImDrawListPtr dl, Vector2 min, Vector2 max, bool menusOnly)
    {
        Read();
        hits.Clear();
        // Shadows and names stick out of a frame a little.
        var edge = new Vector2(Theme.Px(40f));
        foreach (var a in areas)
            if ((a.Menu || !menusOnly) && a.Min.X < max.X + edge.X && a.Max.X > min.X - edge.X && a.Min.Y < max.Y + edge.Y && a.Max.Y > min.Y - edge.Y)
                hits.Add(a);
        if (hits.Count == 0) return;

        // Every draw command has a rectangle it may draw in: repeat it once for each part that is left around the windows.
        commands.Clear();
        ref var buffer = ref dl.CmdBuffer;
        for (var i = 0; i < buffer.Size; i++)
        {
            var command = buffer[i];
            if (command.UserCallback != null) { commands.Add(command); continue; }
            if (command.ElemCount == 0) continue;
            pieces.Clear();
            pieces.Add(command.ClipRect);
            foreach (var hole in hits)
            {
                next.Clear();
                foreach (var p in pieces) Around(p, hole);
                pieces.Clear();
                pieces.AddRange(next);
            }
            foreach (var p in pieces)
            {
                command.ClipRect = p;
                commands.Add(command);
            }
        }
        buffer.Resize(commands.Count);
        for (var i = 0; i < commands.Count; i++) buffer[i] = commands[i];
        dl.AddDrawCmd();
    }

    /// <summary>The up to four rectangles of p (left, top, right, bottom) that lie around the hole.</summary>
    private static void Around(Vector4 p, Area hole)
    {
        var l = MathF.Max(p.X, hole.Min.X);
        var t = MathF.Max(p.Y, hole.Min.Y);
        var r = MathF.Min(p.Z, hole.Max.X);
        var b = MathF.Min(p.W, hole.Max.Y);
        if (l >= r || t >= b) { next.Add(p); return; }
        if (t > p.Y) next.Add(new Vector4(p.X, p.Y, p.Z, t));
        if (b < p.W) next.Add(new Vector4(p.X, b, p.Z, p.W));
        if (l > p.X) next.Add(new Vector4(p.X, t, l, b));
        if (r < p.Z) next.Add(new Vector4(r, t, p.Z, b));
    }
}
