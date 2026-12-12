using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

public class EngineTests
{
    static Dictionary<string, object> Set(string key, object value) => new() { [key] = value };

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++) await Task.Delay(10);
        Assert.True(done(), "timed out");
    }

    static void Session(Func<DeviceSession, FakeLink, Task> test) => UiThread.Run(async ui =>
    {
        var driver = new FakeDriver();
        using var s = new DeviceSession(driver.Record("a"), driver, ui.Post);
        await test(s, driver.Links["a"]);
    });

    [Fact]
    public void Changes_show_at_once_and_quick_ones_are_merged() => Session(async (s, link) =>
    {
        await s.RefreshAsync();
        Assert.Equal("ok", s.StatusKind);
        link.Slow = new TaskCompletionSource();
        s.Set(Set(Keys.Brightness, 20));
        Assert.Equal(20, s.Shown!.Int(Keys.Brightness));
        Assert.Equal(10, s.Confirmed!.Int(Keys.Brightness));
        await Until(() => link.Sent.Count == 1);
        for (int i = 21; i <= 60; i++) s.Set(Set(Keys.Brightness, i));
        s.Set(Set(Keys.Power, true));
        link.Slow.SetResult();
        await Until(() => !s.Busy);

        Assert.Equal(2, link.Sent.Count); // the first, and everything that came after it together
        Assert.Equal(60, link.Sent[1][Keys.Brightness]);
        Assert.Equal(true, link.Sent[1][Keys.Power]);
        Assert.Equal(60, s.Confirmed!.Int(Keys.Brightness));
        Assert.Same(s.Confirmed, s.Shown);
    });

    [Fact]
    public void A_failed_change_goes_back_to_what_the_device_is() => Session(async (s, link) =>
    {
        await s.RefreshAsync();
        link.Fail = new LedException("It's unplugged.");
        s.Set(Set(Keys.Brightness, 99));
        await Until(() => !s.Busy);
        Assert.Equal(("error", "It's unplugged."), (s.StatusKind, s.StatusText));
        Assert.Equal(10, s.Shown!.Int(Keys.Brightness));

        link.Fail = null;
        await s.RefreshAsync();
        Assert.Equal("ok", s.StatusKind);
    });

    [Fact]
    public void A_device_that_lacks_details_is_never_contacted() => Session(async (s, link) =>
    {
        link.Missing = "Enter the key.";
        await s.RefreshAsync();
        Assert.Equal(("setup", "Enter the key."), (s.StatusKind, s.StatusText));
        Assert.Equal(0, link.Reads);
    });

    [Fact]
    public void Held_devices_are_left_alone() => Session(async (s, link) =>
    {
        await s.RefreshAsync();
        bool hold = true;
        s.Hold = () => hold;
        link.Report(link.State.With(Set(Keys.Brightness, 77)));
        await s.RefreshAsync();
        await Task.Delay(20);
        Assert.Equal((1, 10), (link.Reads, s.Shown!.Int(Keys.Brightness)!.Value));

        hold = false;
        link.Report(link.State.With(Set(Keys.Brightness, 77)));
        await Until(() => s.Shown!.Int(Keys.Brightness) == 77);
    });

    [Fact]
    public void Devices_that_adjust_themselves_are_read_back() => Session(async (s, link) =>
    {
        await s.RefreshAsync();
        link.ReadBack = true;
        s.Set(Set(Keys.Power, true));
        await Until(() => link.Reads == 2);
    });

    static void Hub(Func<DeviceHub, FakeDriver, AppConfig, List<string>, Task> test, params string[] saved) => UiThread.Run(async ui =>
    {
        var driver = new FakeDriver();
        var config = new AppConfig { IsDemo = true }; // never writes a file
        foreach (var id in saved) config.Devices.Add(driver.Record(id, "10.0.0.1"));
        var log = new List<string>();
        using var hub = new DeviceHub(config, [driver, new FakeDriver("other")], ui.Post, log.Add);
        await test(hub, driver, config, log);
    });

    [Fact]
    public void Any_number_of_devices_work_side_by_side() => Hub(async (hub, driver, _, _) =>
    {
        hub.Start();
        await Until(() => hub.Sessions.All(s => s.StatusKind == "ok"));
        hub.Sessions[1].Set(Set(Keys.Brightness, 50));
        await Until(() => driver.Links["b"].Sent.Count == 1 && !hub.Sessions[1].Busy);
        Assert.Equal([10, 50, 10], hub.Sessions.Select(s => s.Shown!.Int(Keys.Brightness)!.Value));
        Assert.Empty(driver.Links["a"].Sent);
    }, "a", "b", "c");

    [Fact]
    public void Searching_lists_devices_and_updates_moved_ones() => Hub(async (hub, driver, config, _) =>
    {
        driver.OnNetwork.AddRange([new("fake", Kinds.Light, "known", "", "10.0.0.9"), new("fake", Kinds.Light, "new", "New one", "10.0.0.5")]);
        int listChanges = 0;
        hub.ListChanged += () => listChanges++;
        var r = await hub.SearchAsync(driver);

        Assert.Equal(["known", "new"], r.Devices.Select(c => c.Found.HardwareId));
        Assert.Same(hub.Sessions[0], r.Devices[0].Saved);
        Assert.Null(r.Devices[1].Saved);
        Assert.Equal(["known"], r.Moved.Select(s => s.Record.HardwareId));
        Assert.Equal(["quiet"], r.NotHeard.Select(s => s.Record.HardwareId));
        Assert.Equal(["10.0.0.9", "10.0.0.1"], config.Devices.Select(d => d.Address)); // nothing is added
        Assert.Equal((1, 1), (driver.Links["known"].Resets, listChanges));
        Assert.Empty((await hub.SearchAsync(driver)).Moved);
    }, "known", "quiet");

    [Fact]
    public void A_device_paired_again_is_matched_by_its_address() => Hub(async (hub, driver, _, _) =>
    {
        driver.OnNetwork.Add(new("fake", Kinds.Light, "fresh", "", "10.0.0.1"));
        Assert.Null((await hub.SearchAsync(driver)).Devices[0].Was); // this brand keeps its IDs, so it's another device

        driver.PairingChangesId = true;
        Assert.Same(hub.Sessions[0], (await hub.SearchAsync(driver)).Devices[0].Was);

        driver.OnNetwork.Add(new("fake", Kinds.Light, "old", "", "10.0.0.1"));
        Assert.Null((await hub.SearchAsync(driver)).Devices[0].Was); // the saved one is still there
    }, "old");

    [Fact]
    public void Reconnecting_keeps_the_device_and_takes_the_new_details() => Hub(async (hub, driver, config, _) =>
    {
        var session = hub.Sessions[0];
        hub.Rename(session, "Desk");
        session.Record.Set("key", "old key");
        session.Record.Set("extra", "gone after this");
        string id = session.Id;
        var fresh = new FoundDevice("fake", Kinds.Light, "new-id", "Bulb", "10.0.0.8", "its key") { Settings = new Dictionary<string, string> { ["version"] = "3.5" } }.ToRecord();
        fresh.Set("key", "new key");
        hub.Replace(session, fresh);

        var r = Assert.Single(config.Devices);
        Assert.Equal((id, "Desk", "new-id", "10.0.0.8", "new key", "3.5", ""), (r.Id, r.Name, r.HardwareId, r.Address, r.Get("key"), r.Get("version"), r.Get("extra")));
        Assert.Equal(1, driver.Links["old"].Resets);
        await Task.CompletedTask;
    }, "old");

    [Fact]
    public void Trying_a_device_reads_it_without_saving_it() => Hub(async (hub, driver, config, _) =>
    {
        Assert.False((await hub.TryAsync(driver.Record("a", "10.0.0.2"))).On);
        driver.NextFails = new LedException("Wrong key.");
        Assert.Equal("Wrong key.", (await Assert.ThrowsAsync<LedException>(() => hub.TryAsync(driver.Record("b")))).Message);
        Assert.Empty(config.Devices);
        Assert.All(driver.Links.Values, l => Assert.True(l.Disposed));
    });

    [Fact]
    public void Tuya_devices_with_another_protocol_are_turned_down_unless_the_cloud_is_used()
    {
        Assert.Null(TuyaDriver.Describe(new("a", "10.0.0.5", "3.5"), "local").Problem);
        Assert.Contains("3.3", TuyaDriver.Describe(new("a", "10.0.0.5", "3.3"), "local").Problem);
        Assert.Null(TuyaDriver.Describe(new("a", "10.0.0.5", "3.3"), "auto").Problem);
    }

    [Fact]
    public void The_key_lookup_uses_the_account_in_settings()
    {
        var config = new AppConfig();
        var lookup = new TuyaDriver(config).Lookup!;
        Assert.False(lookup.Ready);
        foreach (var f in lookup.Fields) lookup.SetField(f.Key, f.Options.Count > 0 ? "us" : "v-" + f.Key);
        Assert.True(lookup.Ready);
        Assert.Equal(("us", "v-api_key", "v-api_secret"), (config.Cloud.Region, config.Cloud.ApiKey, config.Cloud.ApiSecret));
        Assert.All(lookup.Fields, f => Assert.StartsWith(f.Options.Count > 0 ? "us" : "v-", lookup.GetField(f.Key)));
    }

    [Fact]
    public void Removing_one_device_keeps_the_others() => Hub((hub, _, config, _) =>
    {
        var keep = hub.Sessions[1];
        hub.Remove(hub.Sessions[0]);
        Assert.Same(keep, Assert.Single(hub.Sessions));
        Assert.Equal("b", Assert.Single(config.Devices).HardwareId);
        return Task.CompletedTask;
    }, "a", "b");

    [Fact]
    public void Devices_from_an_unknown_driver_are_kept_but_not_used() => UiThread.Run(ui =>
    {
        var config = new AppConfig { IsDemo = true };
        config.Devices.Add(new DeviceRecord { Driver = "from-the-future", Kind = Kinds.Light });
        using var hub = new DeviceHub(config, [new FakeDriver()], ui.Post, _ => { });
        Assert.Empty(hub.Sessions);
        Assert.Single(config.Devices);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("local", true, false, true)]
    [InlineData("local", false, true, false)] // saved cloud details don't count when the cloud isn't chosen
    [InlineData("cloud", true, false, false)]
    [InlineData("auto", false, true, true)]
    public void A_tuya_light_is_ready_when_its_chosen_connection_is(string mode, bool key, bool cloud, bool ready)
    {
        var config = new AppConfig { Connection = mode };
        if (cloud) (config.Cloud.ApiKey, config.Cloud.ApiSecret) = ("id", "secret");
        var record = new DeviceRecord { Driver = "tuya", Kind = Kinds.Light };
        if (key) record.Set("key", "0123456789abcdef");
        using var link = new TuyaDriver(config).Connect(record);
        Assert.Equal(ready, link.Missing == null);
    }

    [Fact]
    public void A_light_that_was_paired_again_is_recognised_by_its_address()
    {
        Discovery.Found old = new("old", "10.0.0.5", "3.5"), fresh = new("new", "10.0.0.5", "3.5"), other = new("other", "10.0.0.6", "3.5");
        Assert.Equal("new", TuyaLight.NewIdAt("old", "10.0.0.5", [other, fresh]));
        Assert.Null(TuyaLight.NewIdAt("old", "10.0.0.5", [other]));
        Assert.Null(TuyaLight.NewIdAt("old", "10.0.0.5", [old, fresh])); // still there, so nothing changed
        Assert.Null(TuyaLight.NewIdAt("old", "10.0.0.5", []));
    }

    [Fact]
    public void Driver_ids_are_unique_and_the_demo_has_the_same_ones()
    {
        var ids = Drivers.All(new AppConfig()).Select(d => d.Id).ToList();
        Assert.Equal(ids.Distinct(), ids);
        Assert.Equal(ids, Drivers.All(Demo.Config()).Select(d => d.Id));
    }
}
