namespace HomeControl.Core;

/// <summary>Values of <see cref="Keys.Mode"/> the app knows, with pictures and colours of their own.</summary>
public static class ClimateModes
{
    public const string Auto = "auto", Cool = "cool", Dry = "dry", Fan = "fan", Heat = "heat";
    public static readonly string[] All = [Auto, Cool, Dry, Fan, Heat];

    public static string Name(string mode) => mode.Length == 0 ? "" : char.ToUpper(mode[0]) + mode[1..];
}

/// <summary>An air conditioner's state in the words the screens use. Temperatures are in °C.</summary>
public sealed class ClimateState(DeviceState state)
{
    public bool On => state.On;
    public string Mode => state.Text(Keys.Mode) ?? "";
    public int? Target => state.Int(Keys.TargetTemp);
    public int? Room => state.Int(Keys.RoomTemp);
    public bool Heating => Mode == ClimateModes.Heat;

    /// <summary>What it's doing, in lower case: "cooling", "off".</summary>
    public string Doing => !On ? "off" : Mode switch
    {
        ClimateModes.Cool => "cooling",
        ClimateModes.Heat => "heating",
        ClimateModes.Dry => "drying",
        ClimateModes.Fan => "fan only",
        "" => "on",
        _ => Mode,
    };

    public string Describe()
    {
        if (!On) return "Off";
        return (Mode, Target) switch
        {
            (ClimateModes.Cool, { } t) => $"Cooling to {t} °C",
            (ClimateModes.Heat, { } t) => $"Heating to {t} °C",
            (ClimateModes.Dry, _) => "Drying the air",
            (ClimateModes.Fan, _) => "Fan only",
            ("", { } t) => $"On · {t} °C",
            (_, { } t) => $"{ClimateModes.Name(Mode)} · {t} °C",
            _ => char.ToUpper(Doing[0]) + Doing[1..],
        };
    }
}
