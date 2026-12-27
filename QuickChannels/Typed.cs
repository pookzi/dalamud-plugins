using System;
using System.Collections.Generic;

namespace QuickChannels;

/// <summary>Decides if what is typed so far is a channel command with a space after it.</summary>
internal static class Typed
{
    private static readonly HashSet<string> Channels = All();

    private static HashSet<string> All()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "/s", "/say", "/p", "/party", "/a", "/alliance", "/y", "/yell", "/sh", "/shout", "/fc", "/freecompany",
            "/e", "/echo", "/n", "/novice", "/b", "/beginner", "/pt", "/pvpteam",
        };
        for (var i = 1; i <= 8; i++)
            foreach (var name in new[] { "/l", "/linkshell", "/cwl", "/cwlinkshell" }) set.Add(name + i);
        return set;
    }

    public static bool IsReply(string text) => text.ToLowerInvariant() is "/r " or "/reply ";

    /// <summary>The command to run when the text is a channel, or a tell with its full target, and one space after it.</summary>
    public static string? Command(string text)
    {
        if (text.Length < 3 || text[0] != '/' || text[^1] != ' ') return null;
        var body = text[..^1];
        if (Channels.Contains(body)) return body;
        // "/t First Last@World ": three words, the world given.
        var words = body.Split(' ');
        return words[0].ToLowerInvariant() is "/t" or "/tell" && IsTarget(words) ? body : null;
    }

    private static bool IsTarget(string[] words)
    {
        if (words.Length != 3) return false;
        var at = words[2].IndexOf('@');
        return words[1].Length > 1 && at > 0 && at < words[2].Length - 3;
    }
}
