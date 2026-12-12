using System.Net;
using System.Text.Json.Nodes;
using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

public class WizTests
{
    static Dictionary<string, object> D(params (string, object)[] c) => c.ToDictionary(x => x.Item1, x => x.Item2);

    static async Task<(WizDevice Link, DeviceRecord Record)> AddAsync(FakeWiz wiz)
    {
        var driver = new WizDriver(wiz.Port, [IPAddress.Loopback], 200);
        var found = Assert.Single(await driver.FindAsync([]));
        var record = await driver.AddAsync(found);
        return ((WizDevice)driver.Connect(record), record);
    }

    [Fact]
    public async Task A_colour_light_is_found_read_and_changed()
    {
        using var wiz = new FakeWiz();
        var driver = new WizDriver(wiz.Port, [IPAddress.Loopback], 200);
        var found = Assert.Single(await driver.FindAsync([]));
        Assert.Equal((Kinds.Light, "a8bb50112233", "WiZ colour light", "127.0.0.1", null), (found.Kind, found.HardwareId, found.Name, found.Address, found.Needs));
        var record = await driver.AddAsync(found);
        Assert.Equal(("2200", "6500", "10", ""), (record.Get("kelvin_min"), record.Get("kelvin_max"), record.Get("min_dimming"), record.Name));

        var link = (WizDevice)driver.Connect(record);
        Assert.Equal([Keys.Power, Keys.LightMode, Keys.Brightness, Keys.WhiteTemp, Keys.Colour, Keys.Effect], link.Features.Select(f => f.Key));
        var st = await link.ReadAsync();
        Assert.Equal((true, "white", 47, 50, "none"), (st.On, st.Text(Keys.LightMode), st.Int(Keys.Brightness), st.Int(Keys.WhiteTemp), st.Text(Keys.Effect)));

        // A colour: full strength, with the brightness on its own.
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.Colour(0, 100, 80), link.Features));
        Assert.Equal("""{"state":true,"sceneId":0,"dimming":80,"r":255,"g":0,"b":0}""", Sorted(wiz.Pilot, "state", "sceneId", "dimming", "r", "g", "b"));
        Assert.False(wiz.Pilot.ContainsKey("temp"));
        st = await link.ReadAsync();
        Assert.Equal(("colour", 80, new HueSat(0, 100), 50), (st.Text(Keys.LightMode), st.Int(Keys.Brightness), st.Colour(Keys.Colour), st.Int(Keys.WhiteTemp)));

        // Back to white, at its warmest.
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.White(35, 0), link.Features));
        Assert.Equal((2200, 35), ((int)wiz.Pilot["temp"]!, (int)wiz.Pilot["dimming"]!));
        await link.ApplyAsync(D((Keys.Power, false)));
        Assert.False((bool)wiz.Pilot["state"]!);
        Assert.Equal(2200, (int)wiz.Pilot["temp"]!); // switching off changes nothing else
    }

    static string Sorted(JsonObject o, params string[] keys) => new JsonObject(keys.Select(k => KeyValuePair.Create(k, o[k]?.DeepClone()))).ToJsonString();

    [Fact]
    public async Task Its_own_scenes_keep_running_when_only_the_brightness_changes()
    {
        using var wiz = new FakeWiz();
        var (link, _) = await AddAsync(wiz);
        await link.ReadAsync();
        var applied = await link.ApplyAsync(D((Keys.Effect, "1")));
        Assert.Equal(("scene", true), (applied.Values[Keys.LightMode], applied.Values[Keys.Power]));
        Assert.Equal(1, (int)wiz.Pilot["sceneId"]!);
        await link.ApplyAsync(D((Keys.Power, true), (Keys.Brightness, 30)));
        var st = await link.ReadAsync();
        Assert.Equal(("scene", "1", 30), (st.Text(Keys.LightMode), st.Text(Keys.Effect), st.Int(Keys.Brightness)));

        // "None" goes back to white, and so does picking a white.
        await link.ApplyAsync(D((Keys.Effect, "none")));
        st = await link.ReadAsync();
        Assert.Equal(("white", "none"), (st.Text(Keys.LightMode), st.Text(Keys.Effect)));
    }

    [Theory]
    [InlineData("ESP01_SHTW_03", Kinds.Light, "WiZ white light", "power brightness white_temp effect")]
    [InlineData("ESP01_SHDW1C_31", Kinds.Light, "WiZ dimmable light", "power brightness effect")]
    [InlineData("ESP10_SOCKET_06", Kinds.Other, "WiZ plug", "power")]
    [InlineData("", Kinds.Light, "WiZ dimmable light", "power brightness effect")] // old firmware doesn't say
    public async Task Each_kind_of_device_offers_only_what_it_can_do(string module, string kind, string name, string features)
    {
        using var wiz = new FakeWiz { Module = module, Pilot = new() { ["state"] = true, ["dimming"] = 60 } };
        var driver = new WizDriver(wiz.Port, [IPAddress.Loopback], 200);
        var found = Assert.Single(await driver.FindAsync([]));
        Assert.Equal((kind, name), (found.Kind, found.Name));
        var link = driver.Connect(await driver.AddAsync(found));
        Assert.Equal(features.Split(' '), link.Features.Select(f => f.Key));
        var st = await link.ReadAsync();
        Assert.Equal(link.Features.Select(f => f.Key).Order(), st.Values.Keys.Order());
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.White(80, 100), link.Features));
        Assert.Equal((features.Contains("brightness") ? 80 : 60, features.Contains("white_temp")), ((int)wiz.Pilot["dimming"]!, wiz.Pilot.ContainsKey("temp")));
    }

    [Fact]
    public async Task Lost_messages_are_sent_again_and_problems_are_explained()
    {
        using var wiz = new FakeWiz();
        var (link, record) = await AddAsync(wiz);
        wiz.Lose = 2;
        Assert.True((await link.ReadAsync()).On);

        wiz.Refuse = new() { ["message"] = "Invalid params" };
        Assert.Contains("Invalid params", (await Assert.ThrowsAsync<LedException>(() => link.ApplyAsync(D((Keys.Power, true))))).Message);
        record.HardwareId = "ffffffffffff"; // the router gave its address to another one
        Assert.Contains("Another WiZ device", (await Assert.ThrowsAsync<LedException>(() => link.ReadAsync())).Message);
        wiz.Lose = 100;
        Assert.Contains("No reply", (await Assert.ThrowsAsync<LedException>(() => link.ReadAsync())).Message);
    }

    [Fact]
    public async Task Brightness_stays_above_what_the_light_can_do()
    {
        using var wiz = new FakeWiz { Model = null }; // old firmware has no model description
        var (link, _) = await AddAsync(wiz);
        var night = LightMap.ToChanges(LightScenes.Command("Night"), link.Features);
        Assert.Equal(10, night[Keys.Brightness]);
        await link.ApplyAsync(night);
        var st = LightMap.FromDevice(await link.ReadAsync());
        Assert.Equal(10, (int)wiz.Pilot["dimming"]!);
        Assert.Equal((true, 10), (st.IsColour, st.V));
    }

    [Fact]
    public void The_scenes_have_their_own_numbers()
    {
        Assert.Equal(32, Wiz.Scenes.Select(s => s.Id).Distinct().Count());
        Assert.Equal((1, 32), (Wiz.Scenes.Min(s => s.Id), Wiz.Scenes.Max(s => s.Id)));
    }
}

public class WledTests
{
    static Dictionary<string, object> D(params (string, object)[] c) => c.ToDictionary(x => x.Item1, x => x.Item2);

    static WledLight Link(FakeWled w, out DeviceRecord record) =>
        (WledLight)new WledDriver().Connect(record = new DeviceRecord { Driver = WledDriver.DriverId, Kind = Kinds.Light, Address = w.Address });

    [Fact]
    public async Task A_colour_strip_is_read_and_changed()
    {
        using var w = new FakeWled(leds: 60);
        var link = Link(w, out var record);
        int saves = 0;
        link.SettingsChanged += () => saves++;
        var st = await link.ReadAsync();
        // Added by its address alone, it now has its ID and name.
        Assert.Equal(("aabbcc001122", "Shelf", "60", 1), (record.HardwareId, record.Name, record.Get("leds"), saves));
        Assert.Equal([Keys.Power, Keys.Brightness, Keys.Colour, Keys.Effect, Keys.EffectSpeed], link.Features.Select(f => f.Key));
        Assert.Equal(["Solid", "Blink", "Rainbow"], link.Features.Find<ChoiceFeature>(Keys.Effect)!.Options.Select(o => o.Name));
        Assert.Equal((true, 50, new HueSat(0, 100), "3", 50), (st.On, st.Int(Keys.Brightness), st.Colour(Keys.Colour), st.Text(Keys.Effect), st.Int(Keys.EffectSpeed)));

        // Only the brightness: the rainbow goes on.
        await link.ApplyAsync(D((Keys.Power, true), (Keys.Brightness, 100)));
        Assert.Equal("""{"on":true,"bri":255}""", w.Changes[^1].ToJsonString());
        // A colour shows that colour, not the rainbow. An effect picked after that uses it.
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.Colour(240, 100, 20), link.Features));
        Assert.Equal("""{"on":true,"bri":51,"seg":{"col":[[0,0,255]],"fx":0}}""", w.Changes[^1].ToJsonString());
        await link.ApplyAsync(D((Keys.Effect, "1"), (Keys.EffectSpeed, 100)));
        Assert.Equal("""{"on":true,"seg":{"fx":1,"sx":255}}""", w.Changes[^1].ToJsonString());
        st = await link.ReadAsync();
        Assert.Equal((20, new HueSat(240, 100), "1", 100), (st.Int(Keys.Brightness), st.Colour(Keys.Colour), st.Text(Keys.Effect), st.Int(Keys.EffectSpeed)));
        await link.ApplyAsync(D((Keys.Power, false)));
        Assert.Equal("""{"on":false}""", w.Changes[^1].ToJsonString());
        Assert.Equal(1, saves); // nothing new to save
    }

    [Theory]
    [InlineData(1, "power brightness colour effect effect_speed")]
    [InlineData(2, "power brightness effect effect_speed")]
    [InlineData(3, "power light_mode brightness colour effect effect_speed")]
    [InlineData(6, "power brightness white_temp effect effect_speed")]
    [InlineData(7, "power light_mode brightness white_temp colour effect effect_speed")]
    [InlineData(0, "power brightness colour effect effect_speed")]
    public async Task What_it_offers_depends_on_its_leds(int lc, string features)
    {
        using var w = new FakeWled(lc);
        var link = Link(w, out var record);
        var st = await link.ReadAsync();
        Assert.Equal(features.Split(' '), link.Features.Select(f => f.Key));
        Assert.Equal(features.Split(' ').Order(), st.Values.Keys.Order());
        // Known from the start next time, except for the effects.
        Assert.Equal(features.Split(' ').Where(f => !f.StartsWith("effect")), new WledDriver().Connect(record).Features.Select(f => f.Key));
    }

    [Fact]
    public async Task White_leds_are_used_for_white()
    {
        using var w = new FakeWled(7);
        var link = Link(w, out _);
        Assert.Equal("colour", (await link.ReadAsync()).Text(Keys.LightMode));
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.White(100, 100), link.Features));
        Assert.Equal("""{"on":true,"bri":255,"seg":{"col":[[0,0,0,255]],"cct":255,"fx":0}}""", w.Changes[^1].ToJsonString());
        var st = await link.ReadAsync();
        Assert.Equal(("white", 100), (st.Text(Keys.LightMode), st.Int(Keys.WhiteTemp)));
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.Colour(0, 100, 100), link.Features));
        Assert.Equal("[[255,0,0,0]]", w.Changes[^1]["seg"]!["col"]!.ToJsonString());

        // A light that counts its white in Kelvin gets Kelvin back.
        ((JsonObject)w.State["seg"]![0]!)["cct"] = 2700;
        Assert.Equal(0, (await link.ReadAsync()).Int(Keys.WhiteTemp));
        await link.ApplyAsync(LightMap.ToChanges(LightCommand.White(100, 100), link.Features));
        Assert.Equal(6500, (int)w.Changes[^1]["seg"]!["cct"]!);
    }

    [Fact]
    public async Task Music_reaches_every_led()
    {
        using var w = new FakeWled(leds: 600);
        var link = Link(w, out _);
        await link.ReadAsync();
        await link.LiveBeginAsync();
        link.LiveSend(0, 1, 1);
        var first = (await w.Realtime.ReceiveAsync()).Buffer;
        var second = (await w.Realtime.ReceiveAsync()).Buffer;
        Assert.Equal((4 + 489 * 3, 4 + 111 * 3), (first.Length, second.Length));
        Assert.Equal([4, 2, 0, 0, 255, 0, 0], first[..7]);
        Assert.Equal([4, 2, 1, 233, 255, 0, 0], second[..7]); // LED 489
        link.Reset();
        Assert.Throws<LedException>(() => link.LiveSend(0, 1, 1));
    }

    [Fact]
    public async Task Problems_are_explained()
    {
        using var w = new FakeWled();
        var link = Link(w, out var record);
        record.HardwareId = "ffffffffffff";
        Assert.Contains("Another WLED light", (await Assert.ThrowsAsync<LedException>(() => link.ReadAsync())).Message);
        var gone = new WledDriver().Connect(new DeviceRecord { Driver = "wled", Kind = Kinds.Light, Address = "127.0.0.1:1" });
        Assert.Contains("Can't reach", (await Assert.ThrowsAsync<LedException>(() => gone.ReadAsync())).Message);
        Assert.NotNull(new WledDriver().Connect(new DeviceRecord { Driver = "wled", Kind = Kinds.Light }).Missing);
        w.Info = new() { ["something"] = "else" };
        w.Effects = [];
        record.HardwareId = "";
        Assert.True((await link.ReadAsync()).On); // an answer with little in it still works as a plain colour light
    }

    [Fact]
    public void Announcements_are_recognised()
    {
        const string service = "_wled._tcp.local";
        var q = Mdns.Question(service);
        Assert.False(Mdns.Offers(q, service)); // a question isn't an offer
        // An answer as devices send it: the name, a PTR record, and a name that points back into the message.
        byte[] answer = [0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 0, .. q[12..^4], 0, 12, 0x80, 1, 0, 0, 0, 120, 0, 8, 5, .. "shelf"u8, 0xC0, 12];
        Assert.True(Mdns.Offers(answer, service));
        Assert.False(Mdns.Offers(answer, "_http._tcp.local"));
        for (int cut = 0; cut < answer.Length; cut++) Mdns.Offers(answer.AsSpan(0, cut), service); // cut short, it never fails
        byte[] loop = [0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0xC0, 12];
        Assert.False(Mdns.Offers(loop, service)); // a name that points at itself
    }
}
