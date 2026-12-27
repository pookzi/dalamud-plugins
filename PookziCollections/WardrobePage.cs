using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>Every appearance by slot, in pages of icons, with all the pieces that have this look on the right.</summary>
public sealed class WardrobePage
{
    private const int Columns = 6, Rows = 4;
    private const float Cell = 104f;
    private const string Stars = "looks";

    private static readonly (GearSlot Slot, string Name)[] Slots =
    {
        (GearSlot.Head, "Head"), (GearSlot.Body, "Body"), (GearSlot.Hands, "Hands"), (GearSlot.Legs, "Legs"), (GearSlot.Feet, "Feet"),
        (GearSlot.Ears, "Earrings"), (GearSlot.Neck, "Necklace"), (GearSlot.Wrists, "Bracelets"), (GearSlot.Ring, "Ring"),
        (GearSlot.Weapon, "Weapons"), (GearSlot.OffHand, "Off hand"),
    };

    private readonly Configuration config;
    private readonly Action save;
    private readonly Owned owned;
    private readonly Action<uint> tryOn;
    private readonly Filter filter = new();
    private Catalog catalog = new();
    private List<Look> all = new(), shown = new();
    private GearSlot slot = GearSlot.Body;
    private uint weapon;
    private uint jobKind;
    private bool picking;
    private int page, have, seen = -1, seenOwned = -1;
    private Look? picked;
    private Piece? piece;
    private float scroll, tall;

    public WardrobePage(Configuration config, Action save, Owned owned, Action<uint> tryOn) =>
        (this.config, this.save, this.owned, this.tryOn) = (config, save, owned, tryOn);

    public void Fill(Catalog everything)
    {
        catalog = everything;
        weapon = catalog.Weapons.Count > 0 ? catalog.Weapons[0].Id : 0;
        seen = -1;
    }

    private bool Has(Look look) => look.Pieces.Any(p => owned.Has(p.Id));

    private void Refresh()
    {
        if (seen == filter.Version && seenOwned == owned.Version) return;
        (seen, seenOwned) = (filter.Version, owned.Version);
        all = catalog.Looks.GetValueOrDefault(slot, new List<Look>()).Where(l => slot != GearSlot.Weapon || l.Category == weapon)
            .Where(l => filter.Gone || Has(l) || l.Pieces.Any(p => p.Sources.Count == 0 || p.Sources.Any(s => s.Kind != SourceKind.Gone))).ToList();
        have = all.Count(Has);
        shown = all.Where(l => filter.Allows(Has(l), config.IsStarred(Stars, l.Pieces[0].Id)) && l.Pieces.Any(p => (Has(l) && !filter.Searching || filter.Allows(p.Sources)) && filter.Finds(p.Words)))
            .OrderByDescending(l => config.IsStarred(Stars, l.Pieces[0].Id)).ThenByDescending(Has).ToList();
        page = Math.Clamp(page, 0, LastPage);
        if (picked == null || !shown.Contains(picked)) Pick(shown.FirstOrDefault());
    }

    private int LastPage => Math.Max(0, (shown.Count - 1) / (Columns * Rows));

    private void Pick(Look? look)
    {
        picked = look;
        scroll = 0;
        piece = look?.Pieces.FirstOrDefault(p => owned.IsStored(p.Id)) ?? look?.Pieces.FirstOrDefault(p => owned.Has(p.Id)) ?? look?.Pieces.FirstOrDefault(p => filter.Finds(p.Words)) ?? look?.Pieces[0];
    }

    private void Open(GearSlot next, uint kind)
    {
        (slot, weapon, page, seen, picked) = (next, kind, 0, -1, null);
    }

    /// <summary>Goes to the look of one piece, from the outfits.</summary>
    public void Show(Piece wanted)
    {
        FollowJob();
        foreach (var (where, looks) in catalog.Looks)
        {
            if (looks.FirstOrDefault(l => l.Pieces.Contains(wanted)) is not { } look) continue;
            Open(where, look.Category != 0 ? look.Category : weapon);
            picking = false;
            Refresh();
            var at = shown.IndexOf(look);
            if (at >= 0) page = at / (Columns * Rows);
            Pick(look);
            piece = wanted;
            return;
        }
    }

    public void Draw(Canvas c)
    {
        FollowJob();
        Refresh();
        DrawSlots(c);
        var title = slot == GearSlot.Weapon ? catalog.Weapons.FirstOrDefault(w => w.Id == weapon).Name ?? "Weapons" : Slots.First(s => s.Slot == slot).Name;
        var kinds = slot == GearSlot.Weapon;
        c.Progress(title, have, all.Count, 16, 148, kinds ? 214 : 300, 24);
        if (kinds && c.Button(picking ? "Back" : "Change", 236, 147, 82, 26, true, "Pick another kind of weapon")) picking = !picking;
        filter.Draw(c, "looks", 330, 147, 316, 26, true);
        if (kinds && picking) DrawKinds(c, 16, 182);
        else
        {
            DrawGrid(c, 16, 182);
            DrawPaging(c, 16, 602, 630);
        }
        DrawPicked(c, 660, 92, 324, 532);
    }

    private void DrawSlots(Canvas c)
    {
        for (var i = 0; i < Slots.Length; i++)
        {
            var (which, name) = Slots[i];
            var x = 20 + i * 57f + (which >= GearSlot.Weapon ? 6 : 0);
            if (c.Click($"##slot {name}", x, 94, 42, 42, out var over))
            {
                if (slot != which)
                {
                    Open(which, weapon);
                    picking = false;
                }
                else if (which == GearSlot.Weapon) picking = !picking;
            }
            c.Icon(catalog.SlotIcons.GetValueOrDefault(which), x, 94, 42, slot == which || over, slot == which ? Canvas.Gold : Canvas.Bronze);
            if (over) ImGui.SetTooltip(which == GearSlot.Weapon ? slot == which ? "Click to pick another kind of weapon" : "Weapons" : name);
        }
    }

    /// <summary>The kind for the player's job. Another kind that was picked stays until the job changes.</summary>
    private void FollowJob()
    {
        var kind = owned.WeaponKind;
        if (kind == jobKind || catalog.Weapons.All(w => w.Id != kind)) return;
        jobKind = kind;
        if (slot == GearSlot.Weapon) Open(slot, kind);
        else weapon = kind;
    }

    /// <summary>All kinds of weapons, in place of the looks.</summary>
    private void DrawKinds(Canvas c, float x, float y)
    {
        c.Inset(x, y, 630, Rows * Cell - 4);
        var rows = Math.Max(1, (catalog.Weapons.Count + 2) / 3);
        var tall = MathF.Min(40, (Rows * Cell - 16) / rows);
        for (var i = 0; i < catalog.Weapons.Count; i++)
        {
            var (id, name) = catalog.Weapons[i];
            var (kx, ky) = (x + 8 + i / rows * 206, y + 6 + i % rows * tall);
            if (c.Click($"##kind {id}", kx, ky, 202, tall - 3, out var over))
            {
                picking = false;
                Open(GearSlot.Weapon, id);
            }
            var on = id == weapon;
            c.Fill(kx, ky, 202, tall - 3, on ? new(0.45f, 0.33f, 0.05f, 0.85f) : new(1f, 0.9f, 0.7f, over ? 0.14f : 0.05f), 3f);
            var size = tall - 9;
            c.Icon(catalog.WeaponIcons.GetValueOrDefault(id), kx + 4, ky + 3, size);
            c.Text(name, kx + size + 11, ky + (tall - 3) / 2 - 8, 13.5f, on || over ? Canvas.Gold : Canvas.White, 184 - size);
        }
    }

    private void DrawGrid(Canvas c, float x, float y)
    {
        c.Inset(x, y, 630, Rows * Cell - 4);
        if (c.Hover(x, y, 630, Rows * Cell) && ImGui.GetIO().MouseWheel is var wheel && wheel != 0) page = Math.Clamp(page - Math.Sign(wheel), 0, LastPage);
        for (var i = 0; i < Columns * Rows; i++)
        {
            var at = page * Columns * Rows + i;
            if (at >= shown.Count) break;
            var look = shown[at];
            var (cx, cy) = (x + 6 + i % Columns * Cell, y + 6 + i / Columns * (Cell - 2));
            var stored = Has(look);
            if (c.Click($"##look {i}", cx, cy, 96, 94, out var over)) Pick(look);
            // Double click tries it on, as clicking a look does in WoW.
            if (over && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && piece != null) tryOn(piece.Id);
            c.Shade(cx, cy, 96, 94, stored ? new(0.2f, 0.17f, 0.12f, 1f) : new(0.09f, 0.09f, 0.1f, 1f), stored ? new(0.09f, 0.07f, 0.05f, 1f) : new(0.05f, 0.05f, 0.055f, 1f));
            c.Outline(cx, cy, 96, 94, look == picked ? Canvas.Gold : over ? Canvas.White : stored ? Canvas.BronzeLight : new Vector4(0.25f, 0.24f, 0.22f, 1f), 2f, look == picked ? 2f : 1f);
            var front = look.Pieces.FirstOrDefault(p => owned.IsStored(p.Id)) ?? look.Pieces.FirstOrDefault(p => owned.Has(p.Id)) ?? look.Pieces[0];
            c.Icon(front.Icon, cx + 16, cy + 15, 64, stored);
            if (stored) c.Check(cx + 78, cy + 5, 13);
            if (config.IsStarred(Stars, look.Pieces[0].Id)) c.Star(cx + 4, cy + 4, 15, true);
            if (look.Pieces.Count > 1) c.Text($"{look.Pieces.Count}", cx + 6, cy + 78, 12, Canvas.Soft);
            if (over)
            {
                var from = front.Sources.Count > 0 ? $"\n{Line(front.Sources[0])}" : "";
                ImGui.SetTooltip($"{front.Name}{(look.Pieces.Count > 1 ? $"\nand {look.Pieces.Count - 1} more with this look" : "")}{from}");
            }
        }
        if (shown.Count == 0) c.Centered("Nothing found", x + 315, y + 60, 16, Canvas.Dim);
    }

    private void DrawPaging(Canvas c, float x, float y, float w)
    {
        if (c.Button("<", x + w / 2 - 100, y, 30, 24, page > 0)) page--;
        c.Centered($"Page {page + 1} / {LastPage + 1}", x + w / 2, y + 4, 14, Canvas.White);
        if (c.Button(">", x + w / 2 + 70, y, 30, 24, page < LastPage)) page++;
        if (!owned.KnowsDresser) c.Text("Open your glamour dresser once", x + 2, y + 4, 13, Canvas.Gold, 210);
        else c.Text($"Dresser: {owned.DresserItems} / 800", x + 2, y + 5, 12, Canvas.Soft);
    }

    private void DrawPicked(Canvas c, float x, float y, float w, float h)
    {
        c.Inset(x, y, w, h);
        if (picked is not { } look || piece is not { } one) return;
        c.Shade(x + 2, y + 2, w - 4, 84, new(0.13f, 0.12f, 0.15f, 1f), new(0.05f, 0.045f, 0.045f, 1f));
        c.Icon(one.Icon, x + 14, y + 14, 56, true, Canvas.BronzeLight);
        c.Paragraph(one.Name, x + 82, y + 13, 16, RarityColor(one.Rarity), w - 124, 2);
        var facts = $"Item level {one.ItemLevel}" + (one.Patch.Length > 0 ? $"   Patch {one.Patch}" : "") + (one.Dyes > 0 ? $"   {one.Dyes} dye{(one.Dyes > 1 ? "s" : "")}" : "");
        c.Text(facts, x + 82, y + 59, 12, Canvas.Soft, w - 92);
        var star = look.Pieces[0].Id;
        var starred = config.IsStarred(Stars, star);
        if (c.Click("##star look", x + w - 36, y + 10, 26, 26, out var over))
        {
            config.ToggleStar(Stars, star);
            save();
            seen = -1;
        }
        c.Star(x + w - 34, y + 12, 21, starred);
        if (over) ImGui.SetTooltip(starred ? "Remove the star" : "Star this look, to find it again");

        var (top, room) = (y + 92, h - 92 - 48);
        c.Text(look.Pieces.Count > 1 ? $"{look.Pieces.Count} pieces have this look" : "Where to get it", x + 14, top, 13, Canvas.Gold);
        top += 20;
        room -= 20;
        scroll = c.Scroll("##pieces", scroll, tall, x, top, w, room, 60);
        c.Clip(x + 1, top, w - 12, room);
        var line = top - scroll;
        foreach (var p in look.Pieces)
        {
            var start = line;
            var height = MeasureHeight(p);
            if (line < top + room && line + height > top)
            {
                var (from, to) = (MathF.Max(line, top), MathF.Min(line + height, top + room));
                var on = false;
                if (to - from > 2 && c.Click($"##piece {p.Id}", x + 4, from, w - 18, to - from, out on)) piece = p;
                if (p == piece) c.Fill(x + 4, line, w - 18, height, new(1f, 0.8f, 0.2f, 0.12f), 3f);
                else if (on) c.Fill(x + 4, line, w - 18, height, new(1f, 1f, 1f, 0.05f), 3f);
                c.Icon(p.Icon, x + 10, line + 6, 30, true);
                var stored = owned.IsStored(p.Id);
                var has = owned.Has(p.Id);
                c.Text(p.Name, x + 48, line + 5, 13.5f, RarityColor(p.Rarity), w - (has ? 88 : 68));
                if (has) c.Check(x + w - 34, line + 6, 12);
                line += 22;
                var state = stored ? owned.InArmoire(p.Id) ? "In your armoire" : "In your glamour dresser" : has ? "You have it, not in the dresser yet" : "";
                if (state.Length > 0) { c.Text(state, x + 48, line, 12, stored ? Canvas.Green : Canvas.Gold); line += 16; }
                foreach (var source in p.Sources.Take(MostSources)) { c.Text(Line(source), x + 48, line, 12, Canvas.White, w - 68); line += 16; }
                if (p.Sources.Count > MostSources) c.Text($"and {p.Sources.Count - MostSources} more ways", x + 48, line, 12, Canvas.Dim);
                if (p.Sources.Count == 0) c.Text("Source not known", x + 48, line, 12, Canvas.Dim);
                if (on && p.Sources.Count > 0) ImGui.SetTooltip(string.Join('\n', p.Sources.Take(12).Select(Line)));
            }
            line = start + height + 4;
        }
        tall = line + scroll - top;
        c.Unclip();

        if (c.Button("Try on", x + w / 2 - 70, y + h - 40, 140, 28)) tryOn(one.Id);
    }

    private const int MostSources = 3;

    private float MeasureHeight(Piece p)
    {
        var lines = Math.Max(1, Math.Min(p.Sources.Count, MostSources) + (p.Sources.Count > MostSources ? 1 : 0)) + (owned.Has(p.Id) ? 1 : 0);
        return 28 + lines * 16;
    }

    public static string Line(Source s) => s.Detail.Length > 0 ? $"{s.Label}: {s.Text} ({s.Detail})" : $"{s.Label}: {s.Text}";

    /// <summary>The game's own colours for names of things.</summary>
    public static Vector4 RarityColor(byte rarity) => rarity switch
    {
        2 => new(0.6f, 0.92f, 0.55f, 1f),
        3 => new(0.4f, 0.62f, 1f, 1f),
        4 => new(0.72f, 0.5f, 0.95f, 1f),
        7 => new(0.93f, 0.55f, 0.75f, 1f),
        _ => Canvas.White,
    };
}
