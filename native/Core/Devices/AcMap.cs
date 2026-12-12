namespace HomeControl.Core;

/// <summary>Between the engine's climate features and Gree's own property names and numbers (<see cref="AcState"/>).</summary>
public static class AcMap
{
    static readonly string[] Modes = ["auto", "cool", "dry", "fan", "heat"];

    /// <summary>The louvre positions: 0 default, 1 swing, 2-6 fixed, 7-11 swinging over one part.</summary>
    static readonly string[] Swing =
        ["default", "swing", "1", "2", "3", "4", "5", "swing_1", "swing_2", "swing_3", "swing_4", "swing_5"];

    static readonly (string Gree, string Key)[] Toggles =
    [
        ("Pow", Keys.Power), ("Tur", Keys.Turbo), ("Quiet", Keys.Quiet), ("SwhSlp", Keys.Sleep),
        ("Lig", Keys.Display), ("Health", Keys.Health), ("Blo", Keys.XFan),
    ];

    /// <summary>Gree properties to features. Properties the engine has no feature for are left out.</summary>
    public static Dictionary<string, object> ToValues(IReadOnlyDictionary<string, int> gree)
    {
        var d = new Dictionary<string, object>();
        foreach (var (g, key) in Toggles)
            if (gree.TryGetValue(g, out var on)) d[key] = on != 0;
        if (gree.TryGetValue("Mod", out var mode)) d[Keys.Mode] = Modes[Math.Clamp(mode, 0, 4)];
        if (gree.TryGetValue("SetTem", out var t)) d[Keys.TargetTemp] = Math.Clamp(t, AcState.MinTemp, AcState.MaxTemp);
        if (new AcState(gree).RoomTemp is { } room) d[Keys.RoomTemp] = room;
        if (gree.TryGetValue("WdSpd", out var fan)) d[Keys.FanSpeed] = fan is >= 1 and <= 5 ? fan.ToString() : "auto";
        if (gree.TryGetValue("SwUpDn", out var v)) d[Keys.SwingVertical] = Swing[Math.Clamp(v, 0, 11)];
        if (gree.TryGetValue("SwingLfRig", out var h)) d[Keys.SwingHorizontal] = Swing[Math.Clamp(h, 0, 11)];
        return d;
    }

    /// <summary>Features to Gree properties. Features a Gree unit doesn't have are ignored.</summary>
    public static Dictionary<string, int> ToGree(IReadOnlyDictionary<string, object> values)
    {
        var d = new Dictionary<string, int>();
        foreach (var (g, key) in Toggles)
            if (values.TryGetValue(key, out var v) && v is bool on) d[g] = !on ? 0 : g == "Quiet" ? 2 : 1;
        if (values.TryGetValue(Keys.Mode, out var m) && m is string mode && Array.IndexOf(Modes, mode) is >= 0 and var i) d["Mod"] = i;
        if (values.TryGetValue(Keys.TargetTemp, out var t) && t is int temp)
        {
            d["SetTem"] = temp;
            d["TemUn"] = 0; // Celsius
        }
        if (values.TryGetValue(Keys.RoomTemp, out var r) && r is int room) d["TemSen"] = room + 40;
        if (values.TryGetValue(Keys.FanSpeed, out var f) && f is string fan) d["WdSpd"] = int.TryParse(fan, out var speed) ? speed : 0;
        if (values.TryGetValue(Keys.SwingVertical, out var sv) && sv is string up && Array.IndexOf(Swing, up) is >= 0 and var u) d["SwUpDn"] = u;
        if (values.TryGetValue(Keys.SwingHorizontal, out var sh) && sh is string side && Array.IndexOf(Swing, side) is >= 0 and var s) d["SwingLfRig"] = s;
        return d;
    }

    public static IReadOnlyList<Choice> SwingChoices(params string[] positions) =>
    [
        new("default", "Default"), new("swing", "Swing"),
        .. positions.Select((name, n) => new Choice((n + 1).ToString(), name)),
        .. positions.Select((name, n) => new Choice($"swing_{n + 1}", $"Swing: {name.ToLowerInvariant()}")),
    ];

    public static readonly IReadOnlyList<Choice> ModeChoices =
        Modes.Select((m, i) => new Choice(m, AcState.ModeNames[i])).ToList();

    public static readonly IReadOnlyList<Choice> FanChoices =
        AcState.FanNames.Select((n, i) => new Choice(i == 0 ? "auto" : i.ToString(), n)).ToList();
}
