using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>The game's outfits: which pieces are in the dresser and where the missing ones come from.</summary>
public sealed class OutfitPage
{
    private const float Row = 46f;
    private const string Stars = "outfits";

    private readonly Configuration config;
    private readonly Action save;
    private readonly Owned owned;
    private readonly Action<IEnumerable<uint>> tryOn;
    private readonly Action<Piece> open;
    private readonly Action<Outfit> makePlate;
    private readonly Filter filter = new();
    private List<Outfit> all = new(), shown = new();
    private Outfit? picked;
    private float scroll, scrollPieces;
    private int seen = -1, seenOwned = -1, have;

    public OutfitPage(Configuration config, Action save, Owned owned, Action<IEnumerable<uint>> tryOn, Action<Piece> open, Action<Outfit> makePlate) =>
        (this.config, this.save, this.owned, this.tryOn, this.open, this.makePlate) = (config, save, owned, tryOn, open, makePlate);

    public void Fill(List<Outfit> outfits)
    {
        all = outfits;
        seen = -1;
    }

    private int Count(Outfit o) => o.Pieces.Count(p => owned.Has(p.Piece.Id));

    private void Refresh()
    {
        if (seen == filter.Version && seenOwned == owned.Version) return;
        (seen, seenOwned) = (filter.Version, owned.Version);
        have = all.Count(o => Count(o) == o.Pieces.Count);
        shown = all.Where(o => filter.Allows(Count(o) == o.Pieces.Count, config.IsStarred(Stars, o.Id)))
            .Where(o => o.Pieces.Any(p => filter.Allows(p.Piece.Sources)))
            .Where(o => filter.Finds(o.Name.ToLowerInvariant()) || o.Pieces.Any(p => filter.Finds(p.Piece.Words)))
            .OrderByDescending(o => config.IsStarred(Stars, o.Id)).ThenByDescending(o => (float)Count(o) / o.Pieces.Count).ToList();
        if (picked == null || !shown.Contains(picked)) picked = shown.FirstOrDefault();
    }

    public void Draw(Canvas c)
    {
        Refresh();
        c.Progress("Outfits", have, all.Count, 16, 92, 330, 24);
        filter.Draw(c, "outfits", 16, 124, 330, 26, true);
        DrawList(c, 16, 160, 330, 464);
        DrawPicked(c, 360, 92, 624, 532);
    }

    private void DrawList(Canvas c, float x, float y, float w, float h)
    {
        c.Inset(x, y, w, h);
        scroll = c.Scroll("##scroll outfits", scroll, shown.Count * Row, x, y, w, h, Row * 3);
        c.Clip(x + 1, y + 1, w - 12, h - 2);
        var first = (int)(scroll / Row);
        for (var i = first; i < Math.Min(shown.Count, first + (int)(h / Row) + 2); i++)
        {
            var one = shown[i];
            var top = y + i * Row - scroll;
            var count = Count(one);
            var full = count == one.Pieces.Count;
            var (from, to) = (MathF.Max(top, y), MathF.Min(top + Row, y + h));
            var over = false;
            if (to - from > 2 && c.Click($"##outfit {one.Id}", x + 1, from, w - 13, to - from, out over)) (picked, scrollPieces) = (one, 0);
            if (one == picked) c.Shade(x + 2, top + 1, w - 15, Row - 2, new(0.45f, 0.33f, 0.05f, 0.85f), new(0.22f, 0.15f, 0.02f, 0.85f));
            else if (over) c.Fill(x + 2, top + 1, w - 15, Row - 2, new(1f, 0.85f, 0.5f, 0.1f));
            c.Icon(one.Icon, x + 6, top + 4, 38, count > 0, one == picked ? Canvas.Gold : null);
            var starred = config.IsStarred(Stars, one.Id);
            c.Text(one.Name, x + 54, top + 7, 15, full ? Canvas.Gold : count > 0 ? Canvas.White : Canvas.Dim, w - (starred ? 96 : 74));
            c.Text($"{count} / {one.Pieces.Count} pieces", x + 54, top + 25, 12, full ? Canvas.Green : count > 0 ? Canvas.Soft : Canvas.Dim);
            if (starred) c.Star(x + w - 34, top + 7, 15, true);
            // A thin line that fills up with the pieces, as in WoW.
            c.Fill(x + 54, top + 41, w - 74, 2, new(0f, 0f, 0f, 0.6f));
            if (count > 0) c.Fill(x + 54, top + 41, (w - 74) * count / one.Pieces.Count, 2, new(0.15f, 0.7f, 0.2f, 1f));
        }
        c.Unclip();
        if (shown.Count == 0) c.Centered("Nothing found", x + w / 2, y + 40, 15, Canvas.Dim);
    }

    private void DrawPicked(Canvas c, float x, float y, float w, float h)
    {
        c.Inset(x, y, w, h);
        if (picked is not { } one) return;
        var count = Count(one);
        c.Shade(x + 2, y + 2, w - 4, 76, new(0.1f, 0.13f, 0.19f, 1f), new(0.045f, 0.045f, 0.055f, 1f));
        c.Icon(one.Icon, x + 14, y + 13, 50, true, Canvas.BronzeLight);
        c.Text(one.Name, x + 78, y + 15, 21, Canvas.Gold, w - 140);
        c.Text($"{count} of {one.Pieces.Count} pieces collected", x + 78, y + 44, 13, count == one.Pieces.Count ? Canvas.Green : Canvas.Soft);
        var starred = config.IsStarred(Stars, one.Id);
        if (c.Click("##star outfit", x + w - 48, y + 18, 30, 30, out var over))
        {
            config.ToggleStar(Stars, one.Id);
            save();
            seen = -1;
        }
        c.Star(x + w - 46, y + 20, 26, starred);
        if (over) ImGui.SetTooltip(starred ? "Remove the star" : "Star it, so it stays on top");

        const float each = 62f;
        var (top, room) = (y + 84, h - 84 - 50);
        scrollPieces = c.Scroll("##scroll set", scrollPieces, one.Pieces.Count * each, x, top, w, room, each);
        c.Clip(x + 1, top, w - 12, room);
        for (var i = 0; i < one.Pieces.Count; i++)
        {
            var p = one.Pieces[i].Piece;
            var line = top + i * each - scrollPieces;
            if (line + each < top || line > top + room) continue;
            var stored = owned.Has(p.Id);
            var (from, to) = (MathF.Max(line, top), MathF.Min(line + each, top + room));
            var on = false;
            if (to - from > 2 && c.Click($"##set {i}", x + 6, from, w - 22, to - from, out on)) open(p);
            if (on)
            {
                c.Fill(x + 6, line + 1, w - 22, each - 2, new(1f, 1f, 1f, 0.05f), 3f);
                ImGui.SetTooltip(string.Join('\n', p.Sources.Take(12).Select(WardrobePage.Line).Append("Click to see it with everything that looks the same")));
            }
            c.Icon(p.Icon, x + 14, line + 8, 46, stored, stored ? Canvas.BronzeLight : null);
            c.Text(p.Name, x + 74, line + 6, 15, stored ? WardrobePage.RarityColor(p.Rarity) : Canvas.Soft, w - 250);
            if (stored) c.Check(x + w - 44, line + 10, 16);
            if (stored && !owned.IsStored(p.Id)) c.Text("not in the dresser", x + w - 164, line + 11, 12, Canvas.Gold);
            for (var s = 0; s < Math.Min(2, p.Sources.Count); s++) c.Text(WardrobePage.Line(p.Sources[s]), x + 74, line + 25 + s * 16, 12.5f, Canvas.White, w - 100);
            if (p.Sources.Count == 0) c.Text("Source not known", x + 74, line + 25, 12.5f, Canvas.Dim);
        }
        c.Unclip();
        if (c.Button("Try on everything", x + w / 2 - 180, y + h - 40, 170, 28)) tryOn(one.Pieces.Select(p => p.Piece.Id));
        if (c.Button("Make a plate", x + w / 2 + 10, y + h - 40, 170, 28, true, "Starts a glamour plate with this outfit.")) makePlate(one);
    }
}
