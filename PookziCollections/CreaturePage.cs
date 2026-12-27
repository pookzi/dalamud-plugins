using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>The journal for mounts, minions or emotes: a list on the left, the picked one with where it comes from on the right.</summary>
public sealed class CreaturePage
{
    private const float Row = 46f;

    private readonly string id, name, use;
    private readonly Configuration config;
    private readonly Action save;
    private readonly Func<uint, bool> has;
    private readonly Action<uint> summon;
    private readonly Filter filter = new();
    private readonly HashSet<uint> owned = new();
    private List<Creature> all = new(), shown = new();
    private Creature? picked;
    private float scroll;
    private int seen = -1;
    private long nextLook;

    public CreaturePage(string id, string name, string use, Configuration config, Action save, Func<uint, bool> has, Action<uint> summon)
    {
        (this.id, this.name, this.use, this.config, this.save, this.has, this.summon) = (id, name, use, config, save, has, summon);
    }

    public int Have => owned.Count;
    public int All => all.Count;

    public void Fill(List<Creature> creatures)
    {
        all = creatures;
        picked = null;
        seen = -1;
    }

    private void Look()
    {
        var now = Environment.TickCount64;
        var changed = seen != filter.Version;
        if (now >= nextLook)
        {
            nextLook = now + 1500;
            var before = owned.Count;
            owned.Clear();
            foreach (var one in all)
                if (has(one.Id)) owned.Add(one.Id);
            changed |= before != owned.Count;
        }
        if (!changed) return;
        seen = filter.Version;
        shown = all.Where(o => filter.Allows(owned.Contains(o.Id), config.IsStarred(id, o.Id)) && filter.Allows(o.Sources) && filter.Finds(Words(o)))
            .OrderByDescending(o => config.IsStarred(id, o.Id)).ThenByDescending(o => owned.Contains(o.Id)).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (picked == null || !shown.Contains(picked)) picked = shown.FirstOrDefault();
    }

    private static string Words(Creature o) => $"{o.Name} {o.Command} {string.Join(' ', o.Sources.Select(s => $"{s.Label} {s.Text} {s.Detail}"))}".ToLowerInvariant();

    public void Draw(Canvas c)
    {
        Look();
        c.Progress(name, owned.Count, all.Count, 16, 52, 330, 24);
        filter.Draw(c, id, 16, 86, 330, 26, false);
        DrawList(c, 16, 122, 330, 502);
        DrawPicked(c, 360, 52, 624, 572);
    }

    private void DrawList(Canvas c, float x, float y, float w, float h)
    {
        c.Inset(x, y, w, h);
        scroll = c.Scroll($"##scroll {id}", scroll, shown.Count * Row, x, y, w, h, Row * 3);
        c.Clip(x + 1, y + 1, w - 12, h - 2);
        var first = (int)(scroll / Row);
        for (var i = first; i < Math.Min(shown.Count, first + (int)(h / Row) + 2); i++)
        {
            var one = shown[i];
            var top = y + i * Row - scroll;
            var have = owned.Contains(one.Id);
            // Half a row over the edge must not take clicks from what is above or below the list.
            var (from, to) = (MathF.Max(top, y), MathF.Min(top + Row, y + h));
            var over = false;
            if (to - from > 2 && c.Click($"##{id} {one.Id}", x + 1, from, w - 13, to - from, out over)) picked = one;
            if (one == picked) c.Shade(x + 2, top + 1, w - 15, Row - 2, new(0.45f, 0.33f, 0.05f, 0.85f), new(0.22f, 0.15f, 0.02f, 0.85f));
            else if (over) c.Fill(x + 2, top + 1, w - 15, Row - 2, new(1f, 0.85f, 0.5f, 0.1f));
            c.Icon(one.Icon, x + 6, top + 4, 38, have, one == picked ? Canvas.Gold : null);
            var starred = config.IsStarred(id, one.Id);
            c.Text(one.Name, x + 54, top + 7, 15, have ? Canvas.Gold : Canvas.Dim, w - (starred ? 96 : 74));
            c.Text(one.Sources.Count > 0 ? $"{one.Sources[0].Label}: {one.Sources[0].Text}" : "Source not known", x + 54, top + 25, 12, have ? Canvas.Soft : Canvas.Dim, w - 74);
            if (starred) c.Star(x + w - 34, top + 7, 15, true);
            c.Line(x + 6, top + Row, x + w - 14, top + Row, new(1f, 0.85f, 0.6f, 0.07f));
        }
        c.Unclip();
        if (shown.Count == 0) c.Centered("Nothing found", x + w / 2, y + 40, 15, Canvas.Dim);
    }

    private void DrawPicked(Canvas c, float x, float y, float w, float h)
    {
        c.Inset(x, y, w, h);
        if (picked is not { } one) return;
        var have = owned.Contains(one.Id);
        c.Shade(x + 2, y + 2, w - 4, h * 0.62f, new(0.1f, 0.13f, 0.19f, 1f), new(0.045f, 0.045f, 0.055f, 1f));

        c.Icon(one.Icon, x + 16, y + 16, 48, have, have ? Canvas.BronzeLight : Canvas.Dim);
        c.Text(one.Name, x + 78, y + 17, 23, have ? Canvas.Gold : Canvas.Soft, w - 140);
        var facts = new List<string>();
        if (one.Command.Length > 0) facts.Add(one.Command);
        if (one.Patch.Length > 0) facts.Add($"Patch {one.Patch}");
        if (one.Seats > 1) facts.Add($"{one.Seats} seats");
        facts.Add(have ? "Collected" : "Not collected");
        c.Text(string.Join("   ", facts), x + 78, y + 46, 13, have ? Canvas.Green : Canvas.Soft, w - 140);
        var starred = config.IsStarred(id, one.Id);
        if (c.Click($"##star {id}", x + w - 48, y + 18, 30, 30, out var over))
        {
            config.ToggleStar(id, one.Id);
            save();
            seen = -1;
        }
        c.Star(x + w - 46, y + 20, 26, starred);
        if (over) ImGui.SetTooltip(starred ? "Remove the star" : "Star it, so it stays on top");

        if (one.Picture == 0 || !c.Picture(one.Picture, x + 60, y + 78, w - 120, 268, have)) c.Icon(one.Icon, x + w / 2 - 64, y + 148, 128, have, Canvas.Bronze);

        var line = y + 362;
        c.Line(x + 16, line - 6, x + w - 16, line - 6, Canvas.Bronze with { W = 0.7f });
        foreach (var source in one.Sources.Take(4))
        {
            c.Text($"{source.Label}:", x + 18, line, 15, Canvas.Gold);
            var after = c.Width($"{source.Label}:", 15) + 8;
            line += c.Paragraph(source.Detail.Length > 0 ? $"{source.Text} ({source.Detail})" : source.Text, x + 18 + after, line, 15, Canvas.White, w - 40 - after, 2) + 3;
        }
        if (one.Sources.Count > 4) { c.Text($"and {one.Sources.Count - 4} more", x + 18, line, 13, Canvas.Soft); line += 18; }
        if (one.Sources.Count == 0) { c.Text("Nobody has written down where this comes from yet.", x + 18, line, 15, Canvas.Soft); line += 20; }
        line += 6;
        var room = (int)((y + h - 56 - line) / 17);
        if (room > 0) line += c.Paragraph(one.About, x + 18, line, 13.5f, Canvas.Soft, w - 40, room);
        room = (int)((y + h - 60 - line) / 17);
        if (room > 0) c.Paragraph(one.Quote, x + 18, line + 4, 13.5f, Canvas.Dim, w - 40, room);

        if (c.Button(use, x + w / 2 - 80, y + h - 42, 160, 30, have, have ? "" : "You don't have this one yet.")) summon(one.Id);
    }
}
