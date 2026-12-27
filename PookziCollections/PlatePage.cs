using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PookziCollections;

/// <summary>What the plates page needs from the game.</summary>
public sealed class PlateTools
{
    /// <summary>Shows pieces in the fitting room; true takes off what was tried on before.</summary>
    public required Action<IEnumerable<(uint Item, uint Dye1, uint Dye2)>, bool> TryOn;
    public required Func<PlatePlan> Worn;
    /// <summary>The open plate at the dresser (from 1), or 0.</summary>
    public required Func<uint> OpenPlate;
    public required Action<PlatePlan> Fill;
    public required Func<(string Text, bool Good)> Result;
    public required Action Forget;
    /// <summary>Whether the player's job can wear a piece.</summary>
    public required Func<Piece, bool> ForMyJob;
    public required Func<Dye, int> CountDye;
}

/// <summary>Makes glamour plates anywhere: a list of them, the twelve places, and the looks or dyes for the picked place.</summary>
public sealed class PlatePage
{
    private const float ListWide = 196, SlotsX = 226, SlotsWide = 330, SideX = 570, SideWide = 414, RowHigh = 37;
    private const int Columns = 5, Rows = 5;
    private const float Cell = 80;

    private enum Side { Looks, Kinds, Dye1, Dye2 }

    private readonly Configuration config;
    private readonly Action save;
    private readonly Owned owned;
    private readonly PlateTools tools;
    private Catalog catalog = new();
    private List<Look> looks = new();
    private int place = 3, page, seenOwned = -1, seenPlace = -1, tried = -1;
    private uint kind, jobKind, seenKind;
    private string text = "", seenText = "";
    private bool everything, anyJob, seenEverything, seenAnyJob;
    private Side side;
    private float scroll;

    public PlatePage(Configuration config, Action save, Owned owned, PlateTools tools) => (this.config, this.save, this.owned, this.tools) = (config, save, owned, tools);

    public void Fill(Catalog all)
    {
        catalog = all;
        kind = catalog.Weapons.Count > 0 ? catalog.Weapons[0].Id : 0;
    }

    private PlatePlan? Plan => config.Plate >= 0 && config.Plate < config.Plates.Count ? config.Plates[config.Plate] : null;

    /// <summary>Adds a plate and opens it.</summary>
    public void Add(PlatePlan plan)
    {
        config.Plates.Add(plan);
        Open(config.Plates.Count - 1);
        save();
    }

    private void Open(int index)
    {
        (config.Plate, side, tried) = (index, Side.Looks, -1);
        tools.Forget();
    }

    public void Draw(Canvas c)
    {
        if (owned.WeaponKind is var held && held != jobKind && catalog.Weapons.Any(w => w.Id == held)) (jobKind, kind, seenPlace) = (held, held, -1);
        DrawPlates(c);
        if (Plan is not { } plan)
        {
            c.Inset(SlotsX, 92, 758, 532);
            c.Centered("Make a glamour plate here, wherever you are.", 605, 300, 18, Canvas.Gold);
            c.Centered("At your glamour dresser you can then put it into one of the game's plates.", 605, 330, 14, Canvas.Soft);
            return;
        }
        DrawPlaces(c, plan);
        c.Inset(SideX, 92, SideWide, 532);
        if (side is Side.Dye1 or Side.Dye2) DrawDyes(c, plan);
        else if (side == Side.Kinds) DrawKinds(c);
        else DrawLooks(c, plan);
    }

    // ---- The plates ----

    private void DrawPlates(Canvas c)
    {
        const float x = 16, y = 92, high = 424, row = 40;
        c.Inset(x, y, ListWide, high);
        scroll = c.Scroll("##scroll plates", scroll, config.Plates.Count * row, x, y, ListWide, high, row * 2);
        c.Clip(x + 1, y + 1, ListWide - 12, high - 2);
        for (var i = 0; i < config.Plates.Count; i++)
        {
            var one = config.Plates[i];
            var top = y + 2 + i * row - scroll;
            var (from, to) = (MathF.Max(top, y), MathF.Min(top + row, y + high));
            var over = false;
            if (to - from > 2 && c.Click($"##plate {i}", x + 1, from, ListWide - 13, to - from, out over) && i != config.Plate)
            {
                Open(i);
                save();
            }
            if (i == config.Plate) c.Shade(x + 2, top, ListWide - 15, row - 2, new(0.45f, 0.33f, 0.05f, 0.85f), new(0.22f, 0.15f, 0.02f, 0.85f));
            else if (over) c.Fill(x + 2, top, ListWide - 15, row - 2, new(1f, 0.85f, 0.5f, 0.1f));
            if (catalog.Pieces.TryGetValue(one.Items[3] != 0 ? one.Items[3] : one.Items.FirstOrDefault(id => id != 0), out var face)) c.Icon(face.Icon, x + 6, top + 4, 30);
            c.Text(one.Name, x + 44, top + 11, 14, i == config.Plate ? Canvas.Gold : Canvas.White, ListWide - 62);
        }
        c.Unclip();
        if (c.Button("New plate", x, 524, ListWide, 28)) Add(new PlatePlan { Name = $"Plate {config.Plates.Count + 1}" });
        if (c.Button("From what I wear", x, 560, ListWide, 28, true, "Starts a plate with what your character looks like now.")) Add(tools.Worn());
        if (c.Button("Copy", x, 596, 94, 28, Plan != null)) Add(Plan!.Copy());
        var sure = ImGui.GetIO().KeyCtrl;
        if (c.Button("Delete", x + 102, 596, 94, 28, Plan != null && sure, "Hold Ctrl and click to delete this plate.\nThe game's own plates are not touched."))
        {
            config.Plates.RemoveAt(config.Plate);
            Open(Math.Min(config.Plate, config.Plates.Count - 1));
            save();
        }
    }

    // ---- The twelve places ----

    private void DrawPlaces(Canvas c, PlatePlan plan)
    {
        const float y = 126;
        if (c.Search("##plate name", ref plan.Name, SlotsX, 92, SlotsWide, 28, "Name")) save();
        c.Inset(SlotsX, y, SlotsWide, 12 * RowHigh + 6);
        for (var i = 0; i < PlatePlan.Places; i++)
        {
            var (top, x) = (y + 3 + i * RowHigh, SlotsX + 3);
            var piece = catalog.Pieces.GetValueOrDefault(plan.Items[i]);
            var dyes = piece?.Dyes ?? 0;
            var wide = SlotsWide - 6 - (piece != null ? 26 : 0) - dyes * 28;
            if (c.Click($"##place {i}", x, top, wide, RowHigh - 2, out var over)) Go(i, Side.Looks);
            if (i == place) c.Shade(x, top, SlotsWide - 6, RowHigh - 2, new(0.45f, 0.33f, 0.05f, 0.7f), new(0.22f, 0.15f, 0.02f, 0.7f));
            else if (over) c.Fill(x, top, SlotsWide - 6, RowHigh - 2, new(1f, 0.85f, 0.5f, 0.1f));
            c.Icon(piece?.Icon ?? catalog.SlotIcons.GetValueOrDefault(PlatePlan.Slots[i].Slot), x + 3, top + 3, 29, piece != null, i == place ? Canvas.Gold : null);
            if (piece == null)
            {
                c.Text(PlatePlan.Slots[i].Name, x + 42, top + 10, 14, Canvas.Dim);
                continue;
            }
            c.Text(piece.Name, x + 42, top + 4, 13.5f, WardrobePage.RarityColor(piece.Rarity), wide - 46);
            var (state, color) = owned.IsStored(piece.Id) ? (PlatePlan.Slots[i].Name, Canvas.Soft) : owned.Has(piece.Id) ? ("Not in your dresser yet", Canvas.Gold) : ("You don't have this one", new Vector4(1f, 0.4f, 0.35f, 1f));
            c.Text(state, x + 42, top + 20, 11.5f, color, wide - 46);
            if (over) ImGui.SetTooltip(piece.Sources.Count > 0 && !owned.Has(piece.Id) ? $"{piece.Name}\n{WardrobePage.Line(piece.Sources[0])}" : piece.Name);
            if (dyes > 0) DyeBox(c, plan, i, Side.Dye1, x + wide + 2, top + 6);
            if (dyes > 1) DyeBox(c, plan, i, Side.Dye2, x + wide + 30, top + 6);
            var cross = SlotsX + SlotsWide - 25;
            if (c.Click($"##empty {i}", cross - 3, top + 6, 22, 22, out var red))
            {
                plan.Set(i, 0);
                Changed(plan, i);
                tried = -1;
            }
            c.Line(cross + 3, top + 12, cross + 13, top + 22, red ? Canvas.White : Canvas.Dim, 2f);
            c.Line(cross + 13, top + 12, cross + 3, top + 22, red ? Canvas.White : Canvas.Dim, 2f);
        }

        var open = tools.OpenPlate();
        var (result, good) = tools.Result();
        if (c.Button("Try on", SlotsX, 584, 100, 28, !plan.Empty, "Shows the whole plate in the fitting room.")) TryAll(plan);
        if (c.Button(open > 0 ? $"Put into plate {open}" : "Put into a plate", SlotsX + 110, 584, SlotsWide - 110, 28, open > 0 && !plan.Empty,
                open > 0 ? "Fills the plate that is open in the game and empties its other places.\nNothing is saved until you press Save in the game."
                    : "Go to a glamour dresser and open Edit Plates there,\nthen this fills the plate that is open."))
            tools.Fill(plan);
        if (result.Length > 0 && c.Hover(SlotsX, 612, SlotsWide, 20)) ImGui.SetTooltip(result.Replace("; ", "\n").Replace("except: ", "except:\n"));
        c.Text(result, SlotsX, 616, 12, good ? Canvas.Green : Canvas.Gold, SlotsWide);
    }

    private void DyeBox(Canvas c, PlatePlan plan, int i, Side which, float x, float y)
    {
        if (c.Click($"##dye {i} {which}", x, y, 24, 24, out var over)) Go(i, which);
        var dye = catalog.Dyes.GetValueOrDefault((which == Side.Dye1 ? plan.Dye1 : plan.Dye2)[i]);
        c.Fill(x + 2, y + 2, 20, 20, dye != null ? Color(dye) : new(0.08f, 0.08f, 0.08f, 1f), 3f);
        if (dye == null) c.Line(x + 6, y + 18, x + 18, y + 6, Canvas.Dim, 1.5f);
        c.Outline(x + 2, y + 2, 20, 20, i == place && side == which ? Canvas.Gold : over ? Canvas.White : Canvas.Bronze, 3f, 1.5f);
        if (over) ImGui.SetTooltip(dye?.Name ?? "Pick a dye");
    }

    private static Vector4 Color(Dye dye) => new((dye.Color >> 16 & 255) / 255f, (dye.Color >> 8 & 255) / 255f, (dye.Color & 255) / 255f, 1f);

    private void Go(int where, Side what) => (place, side, page) = (where, what, 0);

    private void TryAll(PlatePlan plan)
    {
        tools.TryOn(Enumerable.Range(0, PlatePlan.Places).Where(i => plan.Items[i] != 0).Select(i => (plan.Items[i], plan.Dye1[i], plan.Dye2[i])), true);
        tried = config.Plate;
    }

    /// <summary>Saves, and shows the change in the fitting room.</summary>
    private void Changed(PlatePlan plan, int where)
    {
        save();
        tools.Forget();
        if (!config.PlateTryOn || plan.Items[where] == 0) return;
        if (tried != config.Plate) TryAll(plan);
        else tools.TryOn(new[] { (plan.Items[where], plan.Dye1[where], plan.Dye2[where]) }, false);
    }

    // ---- The side: looks, kinds of weapons or dyes ----

    private void Refresh()
    {
        if (seenOwned == owned.Version && seenPlace == place && seenKind == kind && seenText == text && seenEverything == everything && seenAnyJob == anyJob) return;
        (seenOwned, seenPlace, seenKind, seenText, seenEverything, seenAnyJob) = (owned.Version, place, kind, text, everything, anyJob);
        var words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var slot = PlatePlan.Slots[place].Slot;
        looks = catalog.Looks.GetValueOrDefault(slot, new List<Look>()).Where(l => slot != GearSlot.Weapon || l.Category == kind)
            .Where(l => Allowed(l).Any(p => words.All(w => p.Words.Contains(w, StringComparison.Ordinal))))
            .OrderByDescending(l => Allowed(l).Any(p => owned.IsStored(p.Id))).ThenByDescending(l => Allowed(l).Any(p => owned.Has(p.Id))).ToList();
        page = Math.Clamp(page, 0, LastPage);
    }

    private IEnumerable<Piece> Allowed(Look look) => look.Pieces.Where(p => (everything || owned.Has(p.Id)) && (anyJob || tools.ForMyJob(p)));

    /// <summary>The piece to use for a look: one that is in the dresser already, if there is any.</summary>
    private Piece Best(Look look) => Allowed(look).OrderByDescending(p => owned.IsStored(p.Id)).ThenByDescending(p => owned.Has(p.Id)).ThenByDescending(p => p.Dyes).First();

    private int LastPage => Math.Max(0, (looks.Count - 1) / (Columns * Rows));

    private void DrawLooks(Canvas c, PlatePlan plan)
    {
        Refresh();
        var weapon = PlatePlan.Slots[place].Slot == GearSlot.Weapon;
        var title = weapon ? catalog.Weapons.FirstOrDefault(w => w.Id == kind).Name ?? "Weapon" : PlatePlan.Slots[place].Name;
        c.Text(title, SideX + 12, 102, 16, Canvas.Gold, weapon ? 170 : 200);
        if (weapon && c.Button("Change", SideX + 186, 98, 70, 24)) side = Side.Kinds;
        if (c.Search("##search plates", ref text, SideX + 264, 97, 138, 26)) page = 0;
        Toggle(c, "Also what I don't have", SideX + 12, 130, ref everything);
        Toggle(c, "Also for other jobs", SideX + 214, 130, ref anyJob);
        const float top = 158;
        if (c.Hover(SideX, top, SideWide, Rows * Cell) && ImGui.GetIO().MouseWheel is var wheel && wheel != 0) page = Math.Clamp(page - Math.Sign(wheel), 0, LastPage);
        for (var i = 0; i < Columns * Rows; i++)
        {
            var at = page * Columns * Rows + i;
            if (at >= looks.Count) break;
            var piece = Best(looks[at]);
            var (x, y) = (SideX + 9 + i % Columns * Cell, top + i / Columns * Cell);
            var on = looks[at].Pieces.Any(p => p.Id == plan.Items[place]);
            if (c.Click($"##pick {i}", x, y, Cell - 4, Cell - 4, out var over))
            {
                plan.Set(place, piece.Id);
                Changed(plan, place);
            }
            var (stored, has) = (owned.IsStored(piece.Id), owned.Has(piece.Id));
            c.Shade(x, y, Cell - 4, Cell - 4, has ? new(0.2f, 0.17f, 0.12f, 1f) : new(0.09f, 0.09f, 0.1f, 1f), has ? new(0.09f, 0.07f, 0.05f, 1f) : new(0.05f, 0.05f, 0.055f, 1f));
            c.Outline(x, y, Cell - 4, Cell - 4, on ? Canvas.Gold : over ? Canvas.White : has ? Canvas.BronzeLight : new Vector4(0.25f, 0.24f, 0.22f, 1f), 2f, on ? 2f : 1f);
            c.Icon(piece.Icon, x + 12, y + 12, 52, has);
            if (stored) c.Check(x + 59, y + 5, 12);
            if (over) ImGui.SetTooltip($"{piece.Name}\n{(stored ? owned.InArmoire(piece.Id) ? "In your armoire" : "In your glamour dresser" : has ? "You have it, but it must go in the dresser first" : piece.Sources.Count > 0 ? WardrobePage.Line(piece.Sources[0]) : "Source not known")}");
        }
        if (looks.Count == 0) c.Centered(everything ? "Nothing found" : "Nothing in your collection for this", SideX + SideWide / 2, 330, 15, Canvas.Dim, SideWide - 20);
        const float line = 564;
        if (c.Button("<", SideX + 107, line, 30, 24, page > 0)) page--;
        c.Centered($"Page {page + 1} / {LastPage + 1}", SideX + 207, line + 4, 14, Canvas.White);
        if (c.Button(">", SideX + 277, line, 30, 24, page < LastPage)) page++;
        var show = config.PlateTryOn;
        Toggle(c, "Show every change in the fitting room", SideX + 12, 598, ref show);
        if (show == config.PlateTryOn) return;
        config.PlateTryOn = show;
        save();
    }

    private static void Toggle(Canvas c, string label, float x, float y, ref bool on)
    {
        if (c.Click($"##toggle {label}", x, y, 24 + c.Width(label, 13), 18, out var over)) on = !on;
        c.Inset(x, y + 1, 16, 16);
        c.Outline(x, y + 1, 16, 16, over ? Canvas.White : Canvas.Bronze, 2f);
        if (on) c.Check(x + 3, y + 3, 10);
        c.Text(label, x + 23, y + 1, 13, over ? Canvas.White : Canvas.Soft);
    }

    private void DrawKinds(Canvas c)
    {
        c.Text("Kind of weapon", SideX + 12, 102, 16, Canvas.Gold);
        if (c.Button("Back", SideX + SideWide - 82, 98, 70, 24)) side = Side.Looks;
        var rows = Math.Max(1, (catalog.Weapons.Count + 1) / 2);
        var tall = MathF.Min(34, 484f / rows);
        for (var i = 0; i < catalog.Weapons.Count; i++)
        {
            var (id, name) = catalog.Weapons[i];
            var (x, y) = (SideX + 9 + i / rows * 200, 134 + i % rows * tall);
            if (c.Click($"##plate kind {id}", x, y, 196, tall - 3, out var over)) (kind, side, page) = (id, Side.Looks, 0);
            c.Fill(x, y, 196, tall - 3, id == kind ? new(0.45f, 0.33f, 0.05f, 0.85f) : new(1f, 0.9f, 0.7f, over ? 0.14f : 0.05f), 3f);
            c.Icon(catalog.WeaponIcons.GetValueOrDefault(id), x + 3, y + 2, tall - 7);
            c.Text(name, x + tall + 2, y + (tall - 3) / 2 - 8, 13, id == kind || over ? Canvas.Gold : Canvas.White, 188 - tall);
        }
    }

    private void DrawDyes(Canvas c, PlatePlan plan)
    {
        var first = side == Side.Dye1;
        var colors = first ? plan.Dye1 : plan.Dye2;
        c.Text($"{PlatePlan.Slots[place].Name}: {(first ? "first" : "second")} dye", SideX + 12, 102, 16, Canvas.Gold);
        if (c.Button("Back", SideX + SideWide - 82, 98, 70, 24)) side = Side.Looks;
        if (c.Button("As it is", SideX + 12, 134, 90, 26, true, "Keeps the color the piece has in your dresser.") && colors[place] != 0)
        {
            colors[place] = 0;
            Changed(plan, place);
        }
        var now = catalog.Dyes.GetValueOrDefault(colors[place]);
        c.Text(now?.Name ?? "Keeps the color it has", SideX + 114, 139, 14, Canvas.White, 290);
        // As large as fits: every group of shades starts on its own line.
        var groups = catalog.DyeList.GroupBy(d => d.Shade).ToList();
        var step = 32f;
        while (step > 16 && 174 + groups.Sum(g => MathF.Ceiling(g.Count() / MathF.Floor(390 / step)) * step + 6) > 620) step--;
        var y = 174f;
        foreach (var group in groups)
        {
            var i = 0;
            var across = (int)(390 / step);
            foreach (var dye in group)
            {
                var (dx, dy) = (SideX + 12 + i % across * step, y + i / across * step);
                i++;
                if (c.Click($"##color {dye.Id}", dx, dy, step - 4, step - 4, out var over))
                {
                    colors[place] = dye.Id;
                    Changed(plan, place);
                }
                c.Fill(dx, dy, step - 4, step - 4, Color(dye), 3f);
                var on = dye.Id == colors[place];
                c.Outline(dx, dy, step - 4, step - 4, on ? Canvas.Gold : over ? Canvas.White : new Vector4(0f, 0f, 0f, 0.8f), 3f, on ? 2.5f : 1.2f);
                if (over) ImGui.SetTooltip($"{dye.Name}\n{(tools.CountDye(dye) is var n && n > 0 ? $"{n} in your bags" : "None in your bags")}");
            }
            y += (i + across - 1) / across * step + 6;
        }
    }
}
