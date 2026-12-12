using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace HomeControl.Tests;

/// <summary>A pretend WiZ device: answers the real messages over UDP on this PC, and keeps its state.</summary>
sealed class FakeWiz : IDisposable
{
    readonly UdpClient udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    public readonly List<string> Asked = [];
    public int Port => ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
    public string Mac = "a8bb50112233", Module = "ESP01_SHRGB_03";
    public JsonObject Pilot = new() { ["state"] = true, ["sceneId"] = 0, ["temp"] = 4350, ["dimming"] = 47 };
    public JsonObject? Model = new() { ["cctRange"] = new JsonArray(2200, 2700, 6500, 6500), ["minDimLevel"] = 10 };
    /// <summary>How many messages get lost before the next answer.</summary>
    public int Lose;
    public JsonObject? Refuse;

    public FakeWiz() => _ = Task.Run(async () =>
    {
        while (true)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(); }
            catch (Exception) { return; }
            var q = (JsonObject)JsonNode.Parse(r.Buffer)!;
            string method = (string)q["method"]!;
            lock (Asked) Asked.Add(method);
            if (Lose-- > 0) continue;
            var reply = new JsonObject { ["method"] = method, ["env"] = "pro" };
            if (method == "setPilot" && Refuse != null) reply["error"] = Refuse.DeepClone();
            else if (Answer(method, q["params"] as JsonObject) is { } result) reply["result"] = result;
            else reply["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" };
            await udp.SendAsync(Encoding.UTF8.GetBytes(reply.ToJsonString()), r.RemoteEndPoint);
        }
    });

    JsonObject? Answer(string method, JsonObject? p)
    {
        switch (method)
        {
            case "registration": return new() { ["mac"] = Mac, ["success"] = true };
            case "getSystemConfig": return new() { ["mac"] = Mac, ["moduleName"] = Module, ["fwVersion"] = "1.31.18" };
            case "getModelConfig": return (JsonObject?)Model?.DeepClone();
            case "getPilot":
                var now = (JsonObject)Pilot.DeepClone();
                now["mac"] = Mac;
                return now;
            case "setPilot":
                // Like the real thing: a new look replaces the old one, and the rest stays.
                if (new[] { "temp", "r", "sceneId" }.Any(p!.ContainsKey))
                    foreach (var k in new[] { "temp", "r", "g", "b", "sceneId" }) Pilot.Remove(k);
                foreach (var (k, v) in p) Pilot[k] = v?.DeepClone();
                if (!Pilot.ContainsKey("sceneId")) Pilot["sceneId"] = 0;
                return new() { ["success"] = true };
            default: return null;
        }
    }

    public void Dispose() => udp.Dispose();
}

/// <summary>A pretend WLED light: its JSON pages over HTTP, and its realtime port.</summary>
sealed class FakeWled : IDisposable
{
    readonly TcpListener http = new(IPAddress.Loopback, 0);
    public readonly UdpClient Realtime = new(new IPEndPoint(IPAddress.Loopback, 0));
    public readonly List<JsonObject> Changes = [];
    public string Address => "127.0.0.1:" + ((IPEndPoint)http.LocalEndpoint).Port;
    public JsonObject Info, State;
    public JsonArray Effects = new("Solid", "Blink", "RSVD", "Rainbow", "-");

    public FakeWled(int capabilities = 1, int leds = 60)
    {
        Info = new()
        {
            ["ver"] = "0.15.0", ["name"] = "Shelf", ["mac"] = "aabbcc001122", ["udpport"] = ((IPEndPoint)Realtime.Client.LocalEndPoint!).Port,
            ["leds"] = new JsonObject { ["count"] = leds, ["lc"] = capabilities, ["seglc"] = new JsonArray(capabilities) },
        };
        State = new()
        {
            ["on"] = true, ["bri"] = 128, ["mainseg"] = 0,
            ["seg"] = new JsonArray(new JsonObject { ["id"] = 0, ["col"] = new JsonArray(new JsonArray(255, 0, 0, 0)), ["fx"] = 3, ["sx"] = 128, ["cct"] = 127 }),
        };
        http.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var c = await http.AcceptTcpClientAsync();
                    await ServeAsync(c.GetStream());
                }
                catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException or SocketException { SocketErrorCode: SocketError.OperationAborted or SocketError.Interrupted })
                {
                    return;
                }
                catch (IOException)
                {
                    // the app hung up
                }
            }
        });
    }

    JsonObject Seg => (JsonObject)State["seg"]![0]!;

    async Task ServeAsync(NetworkStream s)
    {
        var head = new StringBuilder();
        var one = new byte[1];
        while (!head.ToString().EndsWith("\r\n\r\n"))
        {
            if (await s.ReadAsync(one) == 0) return;
            head.Append((char)one[0]);
        }
        var lines = head.ToString().Split("\r\n");
        int length = lines.Where(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Select(l => int.Parse(l[15..])).FirstOrDefault();
        var body = new byte[length];
        await s.ReadExactlyAsync(body);

        string page = lines[0].Split(' ')[1];
        JsonNode? answer = page switch { "/json/info" => Info, "/json/eff" => Effects, "/json/state" => State, _ => null };
        if (lines[0].StartsWith("POST"))
        {
            var change = (JsonObject)JsonNode.Parse(body)!;
            lock (Changes) Changes.Add(change);
            foreach (var (k, v) in change)
                if (k != "seg") State[k] = v?.DeepClone();
            if (change["seg"] is JsonObject seg)
                foreach (var (k, v) in seg) Seg[k] = v?.DeepClone();
            answer = new JsonObject { ["success"] = true };
        }
        var content = Encoding.UTF8.GetBytes(answer?.ToJsonString() ?? "Not found");
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(answer == null ? "404 Not Found" : "200 OK")}\r\nContent-Type: application/json\r\nContent-Length: {content.Length}\r\nConnection: close\r\n\r\n"));
        await s.WriteAsync(content);
    }

    public void Dispose()
    {
        http.Stop();
        Realtime.Dispose();
    }
}
