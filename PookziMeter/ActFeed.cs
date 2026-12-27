using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PookziMeter;

/// <summary>
/// Reads the numbers of Advanced Combat Tracker from its OverlayPlugin, which can share them on this PC.
/// Only ever talks to 127.0.0.1. Runs in the background and hands over finished snapshots.
/// </summary>
internal sealed class ActFeed : IDisposable
{
    public const int DefaultPort = 10501;
    private const int RetryMs = 5000, MaxMessage = 8 * 1024 * 1024;

    private sealed record Snapshot(Dictionary<string, MeterTally> Current, double Seconds,
        Dictionary<string, MeterTally> Overall, double OverallSeconds);

    private readonly Func<string, uint> jobByName;
    private readonly object gate = new();
    private readonly Dictionary<string, MeterTally> done = new(); // finished fights added up
    private double doneSeconds, lastSeconds;
    private Dictionary<string, MeterTally> last = new();
    private bool counting; // the fight in "last" was seen live and is not in "done" yet
    private volatile Snapshot? shown;
    private volatile bool connected;
    private CancellationTokenSource? stop;
    private Task? worker;

    public ActFeed(Func<string, uint> jobByName) => this.jobByName = jobByName;

    public bool Connected => connected;
    /// <summary>ACT is connected and has sent a fight.</summary>
    public bool HasData => connected && shown != null;

    public Dictionary<string, MeterTally> Tallies(bool all) => shown is { } s ? all ? s.Overall : s.Current : new();
    public double Seconds(bool all) => shown is { } s ? all ? s.OverallSeconds : s.Seconds : 0;

    public void Start(int port)
    {
        Dispose();
        stop = new CancellationTokenSource();
        var token = stop.Token;
        worker = Task.Run(() => Run(port, token));
    }

    public void Dispose()
    {
        stop?.Cancel();
        try { worker?.Wait(1500); } catch { /* cancelled */ }
        stop?.Dispose();
        stop = null;
        worker = null;
        connected = false;
        Reset();
        shown = null;
    }

    public void Reset()
    {
        lock (gate)
        {
            done.Clear();
            last = new();
            doneSeconds = lastSeconds = 0;
            counting = false;
            if (shown != null) shown = new Snapshot(new(), 0, new(), 0);
        }
    }

    private async Task Run(int port, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.Proxy = null;
                await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), token).ConfigureAwait(false);
                var hello = Encoding.UTF8.GetBytes("{\"call\":\"subscribe\",\"events\":[\"CombatData\"]}");
                await socket.SendAsync(hello, WebSocketMessageType.Text, true, token).ConfigureAwait(false);
                connected = true;
                await Listen(socket, token).ConfigureAwait(false);
            }
            catch { /* ACT is closed or its server is off: try again later */ }
            connected = false;
            try { await Task.Delay(RetryMs, token).ConfigureAwait(false); } catch { return; }
        }
    }

    private async Task Listen(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[32 * 1024];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            var part = await socket.ReceiveAsync(buffer, token).ConfigureAwait(false);
            if (part.MessageType == WebSocketMessageType.Close) return;
            message.Write(buffer, 0, part.Count);
            if (message.Length > MaxMessage) return;
            if (!part.EndOfMessage) continue;
            try { Read(message.GetBuffer().AsMemory(0, (int)message.Length)); }
            catch (JsonException) { /* skip a broken message */ }
            message.SetLength(0);
        }
    }

    private void Read(ReadOnlyMemory<byte> json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Text(root, "type") != "CombatData") return;
        if (!root.TryGetProperty("Encounter", out var encounter) || !root.TryGetProperty("Combatant", out var people) ||
            people.ValueKind != JsonValueKind.Object) return;

        var active = Text(root, "isActive") == "true";
        var seconds = Number(encounter, "DURATION");
        var fight = new Dictionary<string, MeterTally>();
        foreach (var person in people.EnumerateObject())
        {
            var row = person.Value;
            if (row.ValueKind != JsonValueKind.Object) continue;
            // Pets can come as "Pet (Owner)": give their numbers to the owner.
            var name = person.Name;
            var open = name.IndexOf(" (", StringComparison.Ordinal);
            var pet = open > 0 && name.EndsWith(')');
            if (pet) name = name[(open + 2)..^1];
            if (!fight.TryGetValue(name, out var t)) fight[name] = t = new MeterTally { Name = name, IsSelf = name == "YOU" };
            if (!pet) t.Job = jobByName(Text(row, "Job"));
            t.Damage += Number(row, "damage");
            var over = Number(row, "overHeal");
            t.Healing += Math.Max(0, Number(row, "healed") - over);
            t.Overheal += over;
            if (pet) continue; // what happens to a pet did not happen to its owner
            t.Taken += Number(row, "damagetaken");
            t.Deaths += (int)Number(row, "deaths");
        }

        lock (gate)
        {
            // A shorter fight than before is a new one.
            if (counting && seconds < lastSeconds) Finish();
            if (active) counting = true;
            else if (!counting && last.Count == 0 && shown is { Current.Count: 0 }) return; // cleared, nothing new yet
            last = fight;
            lastSeconds = seconds;
            if (counting && !active) Finish();

            var overall = new Dictionary<string, MeterTally>();
            Merge(overall, done);
            if (counting) Merge(overall, last);
            shown = new Snapshot(fight, seconds, overall, doneSeconds + (counting ? seconds : 0));
        }
    }

    private void Finish()
    {
        Merge(done, last);
        doneSeconds += lastSeconds;
        counting = false;
    }

    private static void Merge(Dictionary<string, MeterTally> to, Dictionary<string, MeterTally> from)
    {
        foreach (var (name, f) in from)
        {
            if (!to.TryGetValue(name, out var t)) to[name] = t = new MeterTally { Name = name, IsSelf = f.IsSelf };
            if (f.Job != 0) t.Job = f.Job;
            t.Damage += f.Damage;
            t.Healing += f.Healing;
            t.Overheal += f.Overheal;
            t.Taken += f.Taken;
            t.Deaths += f.Deaths;
        }
    }

    private static string Text(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v.ToString() : "";

    /// <summary>These are whole numbers sent as text; anything after a decimal sign is ignored.</summary>
    private static double Number(JsonElement e, string key)
    {
        double n = 0;
        foreach (var c in Text(e, key))
        {
            if (c is >= '0' and <= '9') n = n * 10 + (c - '0');
            else break;
        }
        return n;
    }
}
