using System.Diagnostics;
using HomeControl.Core;

namespace HomeControl;

/// <summary>probe gree: find and pair Gree units through the driver, read them, blink the first one's display light.</summary>
static class GreeProbe
{
    public static async Task RunAsync(string[] args)
    {
        var sw = Stopwatch.StartNew();
        var cfg = AppConfig.Load();
        var driver = new GreeDriver();
        var found = await driver.FindAsync(cfg.Devices.Where(d => d.Driver == driver.Id).ToList());
        Console.WriteLine($"found {found.Count} units in {sw.ElapsedMilliseconds} ms");
        IDeviceLink? first = null;
        foreach (var f in found)
        {
            var link = driver.Connect(await driver.AddAsync(f));
            first ??= link;
            sw.Restart();
            var st = await link.ReadAsync();
            Console.WriteLine($"  {f.Name} {f.Address} {f.HardwareId} status {sw.ElapsedMilliseconds} ms: " +
                              string.Join(", ", st.Values.Select(v => $"{v.Key}={v.Value}")));
        }
        if (first == null) return;
        bool display = (await first.ReadAsync()).Bool(Keys.Display);
        await first.ApplyAsync(new Dictionary<string, object> { [Keys.Display] = !display });
        Console.WriteLine($"  set display={!display}, read back {(await first.ReadAsync()).Bool(Keys.Display)}");
        await Task.Delay(2000);
        await first.ApplyAsync(new Dictionary<string, object> { [Keys.Display] = display });
        Console.WriteLine($"  restored display={display}, read back {(await first.ReadAsync()).Bool(Keys.Display)}");
    }
}
