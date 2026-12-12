using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeControl.Core;

/// <summary>What a WiZ device is, from the name of the module inside it (ESP01_SHRGB_03, for example).</summary>
public enum WizClass { Colour, TunableWhite, DimmableWhite, Socket }

/// <summary>
/// The WiZ local protocol: one JSON message each way over UDP port 38899, with no key or account.
/// The device has to allow "local communication" in the WiZ app, which it does by default.
/// </summary>
/// <remarks>Checked against pywizlight (MIT), which Home Assistant uses.</remarks>
public static class Wiz
{
    public const int Port = 38899;

    /// <summary>The lowest brightness for devices that don't say.</summary>
    public const int LowestDimming = 10;

    /// <summary>Asks who's there. "register" false: the device isn't asked to send anything later.</summary>
    const string Hello = """{"method":"registration","params":{"phoneMac":"AAAAAAAAAAAA","register":false,"phoneIp":"1.2.3.4","id":"1"}}""";

    /// <summary>The built-in scenes: number, name, and whether lights with tunable or plain white have them too.</summary>
    public static readonly (int Id, string Name, bool Tunable, bool Dimmable)[] Scenes =
    [
        (1, "Ocean", false, false), (2, "Romance", false, false), (3, "Sunset", false, false), (4, "Party", false, false),
        (5, "Fireplace", false, false), (6, "Cozy", true, false), (7, "Forest", false, false), (8, "Pastel colours", false, false),
        (9, "Wake up", true, true), (10, "Bedtime", true, true), (11, "Warm white", true, false), (12, "Daylight", true, false),
        (13, "Cool white", true, false), (14, "Night light", true, true), (15, "Focus", true, false), (16, "Relax", true, false),
        (17, "True colours", false, false), (18, "TV time", true, false), (19, "Plant growth", false, false), (20, "Spring", false, false),
        (21, "Summer", false, false), (22, "Autumn", false, false), (23, "Deep dive", false, false), (24, "Jungle", false, false),
        (25, "Mojito", false, false), (26, "Club", false, false), (27, "Christmas", false, false), (28, "Halloween", false, false),
        (29, "Candlelight", true, true), (30, "Golden white", true, false), (31, "Pulse", true, true), (32, "Steampunk", true, true),
    ];

    public static WizClass ClassOf(string module)
    {
        // ESP01_SHRGB_03: the second part says what it is.
        string what = module.Split('_') is { Length: > 1 } parts ? parts[1] : module;
        return what.Contains("RGB") ? WizClass.Colour : what.Contains("TW") ? WizClass.TunableWhite
             : what.Contains("SOCKET") ? WizClass.Socket : WizClass.DimmableWhite;
    }

    public static string Describe(WizClass c) => c switch
    {
        WizClass.Colour => "WiZ colour light", WizClass.TunableWhite => "WiZ white light", WizClass.Socket => "WiZ plug", _ => "WiZ dimmable light",
    };

    /// <summary>
    /// Sends a request and returns the reply's "result". UDP messages can get lost, so it's sent again until the
    /// device answers; every request here can safely arrive twice.
    /// </summary>
    public static async Task<JsonObject> CallAsync(string ip, string method, JsonObject? parameters = null, int port = Port, CancellationToken ct = default)
    {
        if (!IPAddress.TryParse(ip, out var address)) throw new LedException($"\"{ip}\" isn't a valid IP address.");
        var message = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["method"] = method, ["params"] = parameters?.DeepClone() ?? new JsonObject() });
        using var s = HomeNetwork.UdpSocket();
        var target = new IPEndPoint(address, port);
        var buffer = new byte[4096];
        foreach (int wait in new[] { 400, 700, 1000, 1500 })
        {
            await s.SendToAsync(message, target, ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(wait);
            try
            {
                while (true)
                {
                    var r = await s.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), limit.Token);
                    if (!((IPEndPoint)r.RemoteEndPoint).Address.Equals(address) || Read(buffer, r.ReceivedBytes) is not { } reply) continue;
                    if ((string?)reply["method"] != method) continue; // a late answer to something else
                    if (reply["result"] is JsonObject result) return result;
                    throw new LedException($"The WiZ device refused: {(string?)reply["error"]?["message"] ?? "no reason given"}.");
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // no answer yet: send it again
            }
        }
        throw new LedException($"No reply from the WiZ device at {ip}. Check that it has power and Wi-Fi, and that \"Allow local communication\" is on in the WiZ app's settings.");
    }

    static JsonObject? Read(byte[] data, int length)
    {
        try { return JsonNode.Parse(data.AsSpan(0, length)) as JsonObject; }
        catch (JsonException) { return null; }
    }

    /// <summary>Every WiZ device that answers within the time: address to MAC address.</summary>
    public static async Task<Dictionary<string, string>> ScanAsync(IEnumerable<IPAddress> targets, int listenMs = 3000, int port = Port, CancellationToken ct = default)
    {
        using var s = HomeNetwork.UdpSocket();
        var hello = System.Text.Encoding.ASCII.GetBytes(Hello);
        var to = targets.Distinct().ToList();
        var found = new Dictionary<string, string>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(listenMs);
        var listen = Task.Run(async () =>
        {
            var buffer = new byte[4096];
            while (true)
            {
                try
                {
                    var r = await s.ReceiveFromAsync(buffer, new IPEndPoint(IPAddress.Any, 0), limit.Token);
                    if (Read(buffer, r.ReceivedBytes)?["result"] is JsonObject o && Text(o, "mac") is { Length: > 0 } mac)
                        found[((IPEndPoint)r.RemoteEndPoint).Address.ToString()] = mac.ToLowerInvariant();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (SocketException)
                {
                    // one answer couldn't be read: wait for the next
                }
            }
        }, CancellationToken.None);
        for (int round = 0; round < 3 && !limit.IsCancellationRequested; round++)
        {
            foreach (var t in to)
                try { await s.SendToAsync(hello, new IPEndPoint(t, port)); } catch (SocketException) { }
            try { await Task.Delay(listenMs / 4, limit.Token); } catch (OperationCanceledException) { }
        }
        await listen;
        ct.ThrowIfCancellationRequested();
        return found;
    }

    public static string Text(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    public static int? Number(JsonObject o, string key) =>
        o[key] is not JsonValue v ? null : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) ? (int)Math.Round(d) : null;

    public static bool Flag(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
