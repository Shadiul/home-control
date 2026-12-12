namespace HomeControl.Core;

/// <summary>
/// Something a device can do or report. A driver describes its devices as a list of these, so the
/// rest of the app never needs to know the brand. <see cref="Key"/> identifies it in states and changes;
/// use the names in <see cref="Keys"/> wherever one fits, so the app knows what it means.
/// </summary>
public abstract record Feature(string Key, string Name)
{
    /// <summary>What it does, in a few words. The app has its own text for the keys it knows.</summary>
    public string Description { get; init; } = "";

    /// <summary>The modes (values of <see cref="Keys.Mode"/>) it works in, or null for all of them.</summary>
    public IReadOnlyList<string>? OnlyInModes { get; init; }

    /// <summary>The toggles the device switches off when this one is turned on.</summary>
    public IReadOnlyList<string> TurnsOff { get; init; } = [];

    /// <summary>Whether it does anything in the device's current mode.</summary>
    public bool WorksIn(DeviceState? state) => OnlyInModes == null || state?.Text(Keys.Mode) is not { } mode || OnlyInModes.Contains(mode);
}

/// <summary>On or off. Value: bool.</summary>
public sealed record ToggleFeature(string Key, string Name) : Feature(Key, Name);

/// <summary>A number the user sets. Value: int.</summary>
public sealed record RangeFeature(string Key, string Name, int Min, int Max, int Step = 1, string Unit = "") : Feature(Key, Name);

/// <summary>One of a few options. Value: the option's <see cref="Choice.Value"/> (string).</summary>
public sealed record ChoiceFeature(string Key, string Name, IReadOnlyList<Choice> Options) : Feature(Key, Name);

public sealed record Choice(string Value, string Name);

/// <summary>A colour without its brightness. Value: <see cref="HueSat"/>.</summary>
public sealed record ColourFeature(string Key, string Name) : Feature(Key, Name);

/// <summary>A number the device reports and the user can't set. Value: int.</summary>
public sealed record SensorFeature(string Key, string Name, string Unit = "") : Feature(Key, Name);

/// <summary>Hue 0-360, saturation 0-100.</summary>
public readonly record struct HueSat(int H, int S);

/// <summary>Feature keys the app knows. A driver can add its own for anything else.</summary>
public static class Keys
{
    public const string Power = "power";

    // Lights
    /// <summary>What a light shows: "white" or "colour" (and "scene" or "music" when it reports those).</summary>
    public const string LightMode = "light_mode";
    /// <summary>1-100, for white and colour alike.</summary>
    public const string Brightness = "brightness";
    /// <summary>0 (warm) to 100 (cool).</summary>
    public const string WhiteTemp = "white_temp";
    public const string Colour = "colour";
    /// <summary>A choice of the light's own moving patterns or scenes. Its first option is the plain look.</summary>
    public const string Effect = "effect";
    public const string EffectSpeed = "effect_speed";

    // Climate
    public const string Mode = "mode";
    public const string TargetTemp = "target_temp";
    public const string RoomTemp = "room_temp";
    public const string FanSpeed = "fan_speed";
    public const string SwingVertical = "swing_vertical";
    public const string SwingHorizontal = "swing_horizontal";
    public const string Turbo = "turbo";
    public const string Quiet = "quiet";
    public const string Sleep = "sleep";
    public const string Display = "display";
    public const string Health = "health";
    public const string XFan = "x_fan";
}

/// <summary>
/// A device's values by feature key: bool, int, string or <see cref="HueSat"/> (see each feature type).
/// Never changes; <see cref="With"/> returns a copy.
/// </summary>
public sealed class DeviceState(IReadOnlyDictionary<string, object> values, string via = DeviceState.Local)
{
    public const string Local = "local", Cloud = "cloud";

    public IReadOnlyDictionary<string, object> Values { get; } = values;

    /// <summary>How the state was reached: over the home network or through the brand's cloud.</summary>
    public string Via { get; } = via;

    public bool Has(string key) => Values.ContainsKey(key);
    public bool Bool(string key) => Values.TryGetValue(key, out var v) && v is true;
    public int? Int(string key) => Values.TryGetValue(key, out var v) && v is int i ? i : null;
    public string? Text(string key) => Values.TryGetValue(key, out var v) ? v as string : null;
    public HueSat? Colour(string key) => Values.TryGetValue(key, out var v) && v is HueSat c ? c : null;

    public bool On => Bool(Keys.Power);

    public DeviceState With(IReadOnlyDictionary<string, object> changes, string? newVia = null)
    {
        var d = new Dictionary<string, object>(Values);
        foreach (var (k, v) in changes) d[k] = v;
        return new DeviceState(d, newVia ?? Via);
    }
}
