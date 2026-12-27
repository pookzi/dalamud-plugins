using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziMeter;

/// <summary>What each ability of one person did, or what hit them, shown above the meter while the mouse is on their bar.</summary>
internal sealed class MeterBreakdown
{
    private const float Width = 375f, HeadHeight = 24f, ColumnHeight = 14f, RowHeight = 20f, Pad = 5f, Above = 6f;
    private const float AmountAt = Width - 48f, DirectAt = Width - 104f, CritAt = Width - 142f, HitsAt = Width - 180f;
    private const int MaxRows = 14;
    private const long RefreshMs = 400;
    private static readonly Vector4 Back = new(0.05f, 0.05f, 0.05f, 0.94f), Soft = new(0.72f, 0.72f, 0.72f, 1f);

    private static readonly Vector4 Waste = new(0.85f, 0.45f, 0.35f, 1f);

    /// <summary>Frac: length of the bar. Over: where its overhealing part ends.</summary>
    private readonly record struct Line(uint Icon, string Name, string Hits, string Crit, string Third, string Amount, string Part, float Frac, float Over);

    private sealed class Sum
    {
        public uint Icon;
        public double Amount, Over;
        public int Hits, Crits, Directs;
        public bool OverTime;
    }

    private readonly List<Line> lines = new();
    private readonly Dictionary<string, Sum> sums = new();
    private readonly List<KeyValuePair<string, Sum>> sorted = new();
    private string shownFor = "", footer = "";
    private MeterKind shownKind;
    private long nextRefresh;

    /// <summary>bottom: the middle of the meter's top edge.</summary>
    public void Draw(MeterTally? tally, string name, string value, uint job, MeterKind kind, Vector2 bottom)
    {
        var now = Environment.TickCount64;
        var healing = kind is MeterKind.Healing or MeterKind.Overheal;
        if (now >= nextRefresh || shownFor != name || shownKind != kind)
        {
            nextRefresh = now + RefreshMs;
            shownFor = name;
            shownKind = kind;
            if (kind == MeterKind.Deaths) BuildDeaths(tally); else Build(tally, kind);
        }

        var dl = ImGui.GetForegroundDrawList();
        var px = Theme.Px;
        var height = Pad * 2 + HeadHeight + (lines.Count > 0 ? ColumnHeight + RowHeight * lines.Count : RowHeight);
        if (healing && lines.Count > 0) height += ColumnHeight;
        var size = new Vector2(px(Width + Pad * 2), px(height));
        var vp = ImGui.GetMainViewport();
        var min = new Vector2(bottom.X - size.X * 0.5f, bottom.Y - px(Above) - size.Y);
        min = Vector2.Max(vp.Pos, Vector2.Min(min, vp.Pos + vp.Size - size));
        min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
        var max = min + size;
        dl.AddRectFilled(min, max, Theme.Col(Back));
        Theme.Border(dl, min, max);

        var left = min.X + px(Pad);
        var color = Theme.JobColor(job);
        var y = min.Y + px(Pad + HeadHeight * 0.5f);
        Theme.Text(dl, new Vector2(left + px(2), y), name, 14, color);
        Theme.Text(dl, new Vector2(left + px(Width - 3), y), value, 12, Theme.White, 1f);

        var top = min.Y + px(Pad + HeadHeight);
        if (lines.Count == 0)
        {
            Theme.Text(dl, new Vector2(left + px(2), top + px(RowHeight * 0.5f)), kind == MeterKind.Deaths ? "No details were counted" : "No abilities counted yet in this fight", 12, Soft);
            return;
        }

        y = top + px(ColumnHeight * 0.5f - 1);
        if (kind == MeterKind.Deaths)
        {
            Theme.Text(dl, new Vector2(left + px(2), y), "Last hit before each death", 11, Soft);
            Theme.Text(dl, new Vector2(left + px(AmountAt), y), "Damage", 11, Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(Width - 3), y), "Time", 11, Soft, 1f);
        }
        else
        {
            Theme.Text(dl, new Vector2(left + px(2), y), kind == MeterKind.Taken ? "Hit by" : "Ability", 11, Soft);
            Theme.Text(dl, new Vector2(left + px(HitsAt), y), "Hits", 11, Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(CritAt), y), "Crit", 11, Soft, 1f);
            if (kind != MeterKind.Taken)
                Theme.Text(dl, new Vector2(left + px(DirectAt), y), healing ? "Over" : "Direct", 11, healing ? Waste : Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(AmountAt), y), healing ? "Healing" : "Damage", 11, Soft, 1f);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var a = new Vector2(left, MathF.Round(top + px(ColumnHeight + RowHeight * i)));
            var b = new Vector2(left + px(Width), a.Y + MathF.Round(px(RowHeight - 1)));
            Theme.Bar(dl, a, b, l.Frac, color with { W = 0.55f }, Theme.MeterBg);
            // Overhealing continues the bar, darker and redder.
            if (l.Over > l.Frac) Theme.Fill(dl, a, b, l.Frac, l.Over, Waste with { W = 0.4f });
            var side = b.Y - a.Y;
            if (l.Icon != 0) Theme.Icon(dl, l.Icon, a, a + new Vector2(side), Theme.Col(1, 1, 1, 1));
            var mid = (a.Y + b.Y) * 0.5f;
            Theme.Text(dl, new Vector2(a.X + side + px(3), mid), l.Name, 12, Theme.White);
            Theme.Text(dl, new Vector2(left + px(HitsAt), mid), l.Hits, 11, Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(CritAt), mid), l.Crit, 11, Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(DirectAt), mid), l.Third, 11, healing ? Waste : Soft, 1f);
            Theme.Text(dl, new Vector2(left + px(AmountAt), mid), l.Amount, 12, Theme.White, 1f);
            Theme.Text(dl, new Vector2(left + px(Width - 3), mid), l.Part, 12, Theme.White, 1f);
        }
        if (healing)
            Theme.Text(dl, new Vector2(left + px(2), max.Y - px(Pad + ColumnHeight * 0.5f)), footer, 11, Waste);
    }

    /// <summary>One line for each death, the newest last.</summary>
    private void BuildDeaths(MeterTally? tally)
    {
        lines.Clear();
        if (tally == null) return;
        for (var i = Math.Max(0, tally.Falls.Count - MaxRows); i < tally.Falls.Count; i++)
        {
            var d = tally.Falls[i];
            var (name, icon) = d.Ability is { } key ? AbilityNames.Describe(key, false) : ("Unknown", 0u);
            lines.Add(new Line(icon, Fit(name), "", "", "", d.Ability == null ? "-" : Theme.Short(d.Amount), $"{(int)d.At / 60}:{(int)d.At % 60:00}", 0f, 0f));
        }
    }

    private void Build(MeterTally? tally, MeterKind kind)
    {
        var healing = kind is MeterKind.Healing or MeterKind.Overheal;
        lines.Clear();
        sums.Clear();
        sorted.Clear();
        if (tally == null) return;

        // The same ability can have several ids, such as one for each step of a combo or level.
        double total = 0, over = 0;
        foreach (var a in (kind == MeterKind.Taken ? tally.Hurts : tally.Abilities).Values)
        {
            var amount = healing ? a.Healing : a.Damage;
            var wasted = healing ? a.Overheal : 0;
            if (amount + wasted <= 0) continue;
            var (name, icon) = AbilityNames.Describe(a.Key, healing);
            if (!sums.TryGetValue(name, out var s)) sums[name] = s = new Sum { Icon = icon, OverTime = (a.Key & AbilityTally.OverTime) != 0 };
            s.Amount += amount;
            s.Over += wasted;
            over += wasted;
            s.Hits += healing ? a.HealHits : a.DamageHits;
            s.Crits += healing ? a.HealCrits : a.DamageCrits;
            s.Directs += a.DamageDirects;
            total += amount;
        }
        sorted.AddRange(sums);
        if (kind == MeterKind.Overheal) sorted.Sort(static (a, b) => b.Value.Over.CompareTo(a.Value.Over));
        else sorted.Sort(static (a, b) => b.Value.Amount != a.Value.Amount ? b.Value.Amount.CompareTo(a.Value.Amount) : b.Value.Over.CompareTo(a.Value.Over));
        footer = $"Overhealing: {Theme.Short(over)}, {(total + over > 0 ? 100 * over / (total + over) : 0):0}% of all healing";

        // More than fit: the last line is all the rest together.
        var most = 0.0;
        foreach (var s in sorted) most = Math.Max(most, s.Value.Amount + s.Value.Over);
        var full = sorted.Count > MaxRows ? MaxRows - 1 : sorted.Count;
        for (var i = 0; i < full; i++) lines.Add(Make(sorted[i].Key, sorted[i].Value, total, most, kind));
        if (full < sorted.Count)
        {
            var rest = new Sum();
            for (var i = full; i < sorted.Count; i++)
            {
                rest.Amount += sorted[i].Value.Amount;
                rest.Over += sorted[i].Value.Over;
                rest.Hits += sorted[i].Value.Hits;
                rest.Crits += sorted[i].Value.Crits;
                rest.Directs += sorted[i].Value.Directs;
            }
            lines.Add(Make($"{sorted.Count - full} others", rest, total, Math.Max(most, rest.Amount + rest.Over), kind));
        }
    }

    /// <summary>The name, cut to the room before the first column.</summary>
    private static string Fit(string name)
    {
        var room = Theme.Px(HitsAt - 30f - RowHeight - 3f);
        var fitted = name;
        // A bit is cut from the middle part, so "(DoT)" stays readable.
        var tail = name.EndsWith(" (DoT)", StringComparison.Ordinal) || name.EndsWith(" (HoT)", StringComparison.Ordinal) ? name[^6..] : "";
        var head = name[..^tail.Length];
        while (head.Length > 1 && Theme.TextSize(fitted, 12).X > room)
        {
            head = head[..^1];
            fitted = head.TrimEnd() + "." + tail;
        }
        return fitted;
    }

    private static Line Make(string name, Sum s, double total, double most, MeterKind kind)
    {
        var healing = kind is MeterKind.Healing or MeterKind.Overheal;
        // The game doesn't say whether a tick was critical.
        string Share(int n) => s.OverTime || s.Hits == 0 ? "-" : $"{100.0 * n / s.Hits:0}%";
        var third = kind == MeterKind.Taken ? "" : healing ? $"{100 * s.Over / (s.Amount + s.Over):0}%" : Share(s.Directs);
        return new Line(s.Icon, Fit(name), s.Hits.ToString(), Share(s.Crits), third, Theme.Short(s.Amount),
            $"{(total > 0 ? 100 * s.Amount / total : 0):0.0}%", (float)(s.Amount / most), (float)((s.Amount + s.Over) / most));
    }
}
