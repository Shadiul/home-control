using System.Net;
using System.Net.Sockets;
using System.Text;
using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

/// <summary>How to test a driver without the device: a pretend one on this PC, and the real messages between them.</summary>
public class ExampleDriverTests
{
    sealed class FakeAcme : IDisposable
    {
        readonly UdpClient udp = new(new IPEndPoint(IPAddress.Loopback, 0));
        public int Port => ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        public bool On, Night;
        public int Level = 40;

        public FakeAcme() => _ = Task.Run(async () =>
        {
            while (true)
            {
                UdpReceiveResult r;
                try { r = await udp.ReceiveAsync(); }
                catch (Exception) { return; } // the test is over
                var words = Encoding.UTF8.GetString(r.Buffer).Split(' ');
                if (words is ["set", "on" or "off"]) On = words[1] == "on";
                if (words is ["set", "night" or "day"]) Night = words[1] == "night";
                if (words is ["set", "level", var level]) Level = int.Parse(level);
                string answer = words[0] == "who" ? "acme 42 Desk lamp" : $"{(On ? "on" : "off")} {Level} {(Night ? "night" : "day")}";
                await udp.SendAsync(Encoding.UTF8.GetBytes(answer), r.RemoteEndPoint);
            }
        });

        public void Dispose() => udp.Dispose();
    }

    [Fact]
    public async Task It_is_found_added_read_and_changed()
    {
        using var light = new FakeAcme();
        var driver = new AcmeDriver(light.Port, [IPAddress.Loopback]);
        var found = Assert.Single(await driver.FindAsync([]));
        Assert.Equal(("42", "Desk lamp", "127.0.0.1"), (found.HardwareId, found.Name, found.Address));

        using var link = driver.Connect(await driver.AddAsync(found));
        var st = await link.ReadAsync();
        Assert.Equal(link.Features.Select(f => f.Key).Order(), st.Values.Keys.Order()); // every feature has a value
        await link.ApplyAsync(link.Features.Fit(new Dictionary<string, object> { [Keys.Power] = true, [Keys.Brightness] = 250, ["night_mode"] = true }));
        Assert.Equal((true, 100, true), (light.On, light.Level, light.Night));
    }

    [Fact]
    public async Task A_light_that_is_gone_gives_a_message_for_the_user()
    {
        var gone = new AcmeDriver(1).Connect(new DeviceRecord { Driver = "acme", Kind = Kinds.Light, Address = "127.0.0.1" });
        Assert.Contains("No reply", (await Assert.ThrowsAsync<LedException>(() => gone.ReadAsync())).Message);
    }
}
