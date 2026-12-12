using System.Text.Json.Nodes;
using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

public class SettingsTests
{
    const string Old = """
        {
          "connection": "auto",
          "device": { "id": "light-id", "ip": "192.168.1.50", "version": "3.5", "key": "0123456789abcdef", "name": "My light" },
          "cloud": { "region": "eu", "api_key": "an-id", "api_secret": "a-secret" },
          "app": { "theme": "dark", "close_to_tray": false, "music": { "style": "beat" } },
          "acs": [
            { "name": "Bedroom", "ip": "192.168.1.60", "mac": "aabbccddeeff", "key": "fedcba9876543210", "enc": "gcm" },
            { "name": "", "ip": "192.168.1.61", "mac": "112233445566", "key": "", "enc": "ecb" }
          ],
          "something_else": 5
        }
        """;

    [Fact]
    public void Old_settings_become_devices()
    {
        var c = AppConfig.Parse(Old);
        Assert.Equal(3, c.Devices.Count);

        var light = c.Devices[0];
        Assert.Equal(("tuya", Kinds.Light, "light-id", "192.168.1.50", "My light"),
                     (light.Driver, light.Kind, light.HardwareId, light.Address, light.Name));
        Assert.Equal(("0123456789abcdef", "3.5"), (light.Get("key"), light.Get("version")));

        var ac = c.Devices[1];
        Assert.Equal(("gree", Kinds.Climate, "aabbccddeeff", "192.168.1.60", "Bedroom"),
                     (ac.Driver, ac.Kind, ac.HardwareId, ac.Address, ac.Name));
        Assert.Equal(("fedcba9876543210", "gcm"), (ac.Get("key"), ac.Get("enc")));
        Assert.Equal("Air conditioner", c.Devices[2].DisplayName);

        Assert.Equal(("auto", "dark", false, "beat", "a-secret"),
                     (c.Connection, c.Theme, c.CloseToTray, c.Music.Style, c.Cloud.ApiSecret));
    }

    [Fact]
    public void Saving_keeps_ids_secrets_and_the_old_sections()
    {
        var first = AppConfig.Parse(Old);
        first.Devices[1].Name = "Renamed";
        string saved = first.ToText();
        var again = AppConfig.Parse(saved);

        Assert.Equal(first.Devices.Select(d => d.Id), again.Devices.Select(d => d.Id));
        Assert.Equal("Renamed", again.Devices[1].Name);
        Assert.Equal("0123456789abcdef", again.Devices[0].Get("key"));
        Assert.Equal(saved, again.ToText());

        // An older version can still open the file, and settings this version doesn't know survive.
        var json = JsonNode.Parse(saved)!;
        Assert.Equal("light-id", (string?)json["device"]!["id"]);
        Assert.Equal(2, json["acs"]!.AsArray().Count);
        Assert.Equal(5, (int)json["something_else"]!);
    }

    [Fact]
    public void Removed_devices_dont_come_back_from_the_old_sections()
    {
        var c = AppConfig.Parse(Old);
        c.Devices.Clear();
        Assert.Empty(AppConfig.Parse(c.ToText()).Devices);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "device": { "id": "", "ip": "", "key": "" }, "acs": [] }""")]
    [InlineData("""{ "devices": [ 5, {}, { "name": "no driver" } ] }""")]
    public void Nothing_usable_means_no_devices(string json) => Assert.Empty(AppConfig.Parse(json).Devices);

    [Fact]
    public void New_installs_use_the_home_network_only() => Assert.Equal("local", new AppConfig().Connection);
}
