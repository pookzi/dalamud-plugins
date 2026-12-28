using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PookziAutoSorter.AutoSorter;

/// <summary>What a mod changes in the game. Goes only by the game files it replaces, so it works for mods by anybody.</summary>
public static partial class ModContents
{
    /// <summary>Reads a mod's folder. This can take a moment, so not while the game waits for it.</summary>
    public static SortKind? Read(string folder)
    {
        // Penumbra keeps the lists of files in the .json files at the top of the mod's folder. Which one differs between its versions.
        var texts = Directory.EnumerateFiles(folder, "*.json").Select(File.ReadAllText).ToList();
        var paths = texts.SelectMany(t => GamePath().Matches(t)).Select(m => Slashes().Replace(m.Groups[1].Value, "/"));
        return KindOf(paths) ?? KindOfChanges(texts);
    }

    /// <summary>Null when nothing in it says what the mod is.</summary>
    public static SortKind? KindOf(IEnumerable<string> gamePaths)
    {
        // The same file for every race is one change, not eighteen.
        var files = gamePaths.Select(p => RaceCode().Replace(p.ToLowerInvariant(), "c0000")).ToHashSet();
        var all = new Dictionary<SortKind, int>();
        var models = new Dictionary<SortKind, int>();
        foreach (var file in files)
        {
            if (KindOf(file) is not { } kind) continue;
            all[kind] = all.GetValueOrDefault(kind) + 1;
            if (file.EndsWith(".mdl")) models[kind] = models.GetValueOrDefault(kind) + 1;
        }
        return Decide(k => all.GetValueOrDefault(k), k => models.GetValueOrDefault(k));
    }

    private static SortKind? Decide(Func<SortKind, int> files, Func<SortKind, int> models)
    {
        // Moves often bring props along, and those are clothes or weapons to the game. So moves come first,
        // unless the mod turns the whole body into somebody else, who then also has a few poses.
        var (moves, skills) = (files(SortKind.Animation), files(SortKind.Ability));
        var somebodyElse = skills == 0 && models(SortKind.Outfit) > 0 && files(SortKind.Body) > moves;
        if (moves + skills > 0 && !somebodyElse) return skills > moves ? SortKind.Ability : SortKind.Animation;

        // Outfits can bring a prop that sits on a minion, and jewelry or something to hold. They are still outfits.
        SortKind[] person = [SortKind.Hair, SortKind.Body, SortKind.Face, SortKind.Outfit];
        if (models(SortKind.Creature) > 0 && files(SortKind.Outfit) == 0 && !person.Any(k => models(k) > 0)) return SortKind.Creature;

        // With as many of one as of another, the first one here wins.
        SortKind[] worn = models(SortKind.Outfit) > 0 ? person : [.. person, SortKind.Accessory, SortKind.Weapon];
        // A new shape says more than a new color.
        foreach (var count in new[] { models, files })
        {
            var most = worn.MaxBy(count);
            if (count(most) > 0) return most;
        }

        // These come along with all kinds of mods, so they only count when there is nothing else.
        SortKind[] rest = [SortKind.Creature, SortKind.World, SortKind.Interface, SortKind.Sound];
        var left = rest.MaxBy(files);
        return files(left) > 0 ? left : null;
    }

    private static SortKind? KindOf(string path)
    {
        if (path.StartsWith("chara/equipment/")) return Underwear().IsMatch(path) ? SortKind.Body : SortKind.Outfit;
        if (path.StartsWith("chara/accessory/")) return SortKind.Accessory;
        if (path.StartsWith("chara/weapon/")) return SortKind.Weapon;
        if (path.StartsWith("chara/monster/") || path.StartsWith("chara/demihuman/")) return SortKind.Creature;
        if (path.Contains("/animation/f")) return SortKind.Face; // expressions
        if (path.Contains("/animation/")) return SkillMove().IsMatch(path) ? SortKind.Ability : SortKind.Animation;
        if (path.StartsWith("chara/action/")) return SkillTimeline().IsMatch(path) ? SortKind.Ability : SortKind.Animation;
        // Dances and skills both have effects of their own under made-up names, so only the game's own ones say something.
        if (path.StartsWith("vfx/")) return SkillEffect().IsMatch(path) ? SortKind.Ability : null;
        if (path.Contains("/obj/hair/") || path.Contains("/skeleton/hair/")) return SortKind.Hair;
        if (path.Contains("/obj/face/") || path.Contains("/obj/zear/") || path.Contains("/skeleton/face/")
         || path.StartsWith("chara/common/texture/eye") || path.StartsWith("chara/common/texture/decal_face")) return SortKind.Face;
        if (path.Contains("/skeleton/top/") || path.Contains("/skeleton/met/")) return SortKind.Outfit; // how clothes swing
        if (path.StartsWith("chara/human/") || Skin().IsMatch(path)) return SortKind.Body;
        if (path.StartsWith("bg/") || path.StartsWith("bgcommon/")) return SortKind.World;
        if (path.StartsWith("ui/") || path.StartsWith("common/font")) return SortKind.Interface;
        if (path.StartsWith("sound/") || path.StartsWith("music/")) return SortKind.Sound;
        return null;
    }

    /// <summary>Some mods replace no files and only change numbers, such as how tall a race can be.</summary>
    private static SortKind? KindOfChanges(List<string> texts)
    {
        if (texts.Exists(t => t.Contains("\"Rsp\""))) return SortKind.Body;
        if (texts.Exists(t => HairSkeleton().IsMatch(t))) return SortKind.Hair;
        return texts.Exists(t => GearChange().IsMatch(t)) ? SortKind.Outfit : null;
    }

    [GeneratedRegex("\"((?:chara|vfx|bg|bgcommon|ui|common|sound|music)[\\\\/]+[^\"]+)\"\\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex GamePath();

    /// <summary>The same path can be written with either slash.</summary>
    [GeneratedRegex(@"[\\/]+")]
    private static partial Regex Slashes();

    [GeneratedRegex(@"c\d{4}")]
    private static partial Regex RaceCode();

    /// <summary>What everybody wears under their clothes. Body mods replace it.</summary>
    [GeneratedRegex("^chara/equipment/e(0000|9903)/")]
    private static partial Regex Underwear();

    [GeneratedRegex("/animation/.*/(ability|ws|magic|limitbreak|rol_common)/")]
    private static partial Regex SkillMove();

    [GeneratedRegex("^chara/action/(ability|ws|magic|limitbreak|weapon|mon_sp|rol_common)")]
    private static partial Regex SkillTimeline();

    [GeneratedRegex("^vfx/(action|ws|common|pc_common|limitbreak|omen|lockon|channeling)/")]
    private static partial Regex SkillEffect();

    /// <summary>Where the well-known body mods keep their skins.</summary>
    [GeneratedRegex("^chara/(bibo|nyaughty|common/(texture/)?skin|[^/]*(gen3|tbse|eve|rue|skin|body)[^/]*/)")]
    private static partial Regex Skin();

    [GeneratedRegex("\"Est\".{0,300}?\"Slot\"\\s*:\\s*\"Hair\"", RegexOptions.Singleline)]
    private static partial Regex HairSkeleton();

    [GeneratedRegex("\"(Imc|Eqp|Eqdp|Gmp|Est)\"")]
    private static partial Regex GearChange();
}
