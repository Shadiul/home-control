namespace HomeControl.Core;

/// <summary>Between the engine's light features and <see cref="LightState"/> / <see cref="LightCommand"/>.</summary>
public static class LightMap
{
    public static DeviceState ToDevice(LightState st)
    {
        var d = new Dictionary<string, object>
        {
            [Keys.Power] = st.On, [Keys.LightMode] = st.Mode, [Keys.Brightness] = st.IsColour ? st.V : st.Brightness,
        };
        if (st.HasTemp) d[Keys.WhiteTemp] = st.Temp;
        if (st.HasColour) d[Keys.Colour] = new HueSat(st.H, st.S);
        return new DeviceState(d, st.Via);
    }

    public static LightState FromDevice(DeviceState s)
    {
        int level = s.Int(Keys.Brightness) ?? 100;
        var colour = s.Colour(Keys.Colour);
        return new LightState
        {
            On = s.On, Mode = s.Text(Keys.LightMode) ?? (colour != null && !s.Has(Keys.WhiteTemp) ? "colour" : "white"), Brightness = level, V = level,
            Temp = s.Int(Keys.WhiteTemp) ?? 50, HasTemp = s.Has(Keys.WhiteTemp),
            H = colour?.H ?? 0, S = colour?.S ?? 100, HasColour = colour != null, Via = s.Via,
        };
    }

    public static Dictionary<string, object> ToChanges(LightCommand c) => c.Kind switch
    {
        CommandKind.Power => new() { [Keys.Power] = c.On },
        CommandKind.White => new()
        {
            [Keys.Power] = true, [Keys.LightMode] = "white", [Keys.Brightness] = c.Brightness, [Keys.WhiteTemp] = c.Temp,
        },
        _ => new()
        {
            [Keys.Power] = true, [Keys.LightMode] = "colour", [Keys.Brightness] = c.V, [Keys.Colour] = new HueSat(c.H, c.S),
        },
    };

    /// <summary>The command as a light with these features can follow it: without colour, it's a warm white as bright.</summary>
    public static Dictionary<string, object> ToChanges(LightCommand c, IReadOnlyList<Feature> features) =>
        features.Fit(ToChanges(c.Kind == CommandKind.Colour && !features.Has(Keys.Colour) ? LightCommand.White(c.V, 0) : c));

    /// <summary>
    /// One command that makes the changes, for lights that set white or colour as a whole: what isn't being
    /// changed comes from the light's last known state. Turning off wins over everything else.
    /// </summary>
    public static LightCommand ToCommand(IReadOnlyDictionary<string, object> changes, DeviceState? last)
    {
        if (changes.TryGetValue(Keys.Power, out var on) && on is false) return LightCommand.Power(false);
        var now = FromDevice((last ?? new DeviceState(new Dictionary<string, object>())).With(changes));
        bool colour = changes.ContainsKey(Keys.LightMode) ? now.Mode == "colour"
                    : changes.ContainsKey(Keys.Colour) || (!changes.ContainsKey(Keys.WhiteTemp) && now.Mode == "colour");
        bool only = !changes.Keys.Any(k => k is Keys.LightMode or Keys.Brightness or Keys.WhiteTemp or Keys.Colour);
        return only ? LightCommand.Power(true)
             : colour ? LightCommand.Colour(now.H, now.S, now.V)
             : LightCommand.White(now.Brightness, now.Temp);
    }
}
