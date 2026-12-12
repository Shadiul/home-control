namespace HomeControl.Core;

/// <summary>A look for one light.</summary>
public sealed record LightScene(string Name, LightCommand Command);

public static class LightScenes
{
    public static readonly IReadOnlyList<LightScene> All =
    [
        new("Bright", LightCommand.White(100, 70)),
        new("Reading", LightCommand.White(80, 45)),
        new("Relax", LightCommand.White(35, 0)),
        new("Night", LightCommand.Colour(25, 95, 4)),
        new("Movie", LightCommand.Colour(230, 85, 15)),
        new("Party", LightCommand.Colour(300, 90, 100)),
    ];

    /// <summary>The scenes a light can show: none without brightness, and white or colour only when it has them.</summary>
    public static IReadOnlyList<LightScene> For(IReadOnlyList<Feature> features) =>
        !features.Has(Keys.Brightness) ? []
        : All.Where(s => s.Command.Kind == CommandKind.White ? features.HasWhite() : features.Has(Keys.Colour)).ToList();

    /// <summary>Some lights only have colours.</summary>
    public static bool HasWhite(this IReadOnlyList<Feature> features) =>
        !features.Has(Keys.Colour) || features.Has(Keys.LightMode) || features.Has(Keys.WhiteTemp);

    public static LightCommand Command(string name) => All.First(s => s.Name == name).Command;

    /// <summary>Whether the light looks the way the scene leaves it.</summary>
    public static bool Matches(this LightScene scene, LightState? st, IReadOnlyList<Feature> features)
    {
        var c = scene.Command;
        // A light that can't go as dim as the scene asks shows it at its lowest.
        int Level(int wanted) => Math.Max(wanted, features.Find<RangeFeature>(Keys.Brightness)?.Min ?? 1);
        return st is { On: true } && (c.Kind == CommandKind.White
            ? st.Mode == "white" && st.Brightness == Level(c.Brightness) && (!st.HasTemp || st.Temp == c.Temp)
            : st.IsColour && st.H == c.H && st.S == c.S && st.V == Level(c.V));
    }
}

/// <summary>A device, as a house-wide scene looks at it.</summary>
public sealed record SceneDevice(string Kind, IReadOnlyList<Feature> Features, DeviceState? State);

/// <summary>
/// The scenes on Home. Each works out what to change on every light and air conditioner from what it can do,
/// and leaves other kinds of device alone: a plug may be running a fridge.
/// </summary>
public sealed class HomeScene
{
    public string Name { get; }
    readonly Func<SceneDevice, Dictionary<string, object>?> change;
    readonly Func<IReadOnlyList<SceneDevice>, bool, string> describe;

    HomeScene(string name, Func<SceneDevice, Dictionary<string, object>?> change, Func<IReadOnlyList<SceneDevice>, bool, string> describe)
    {
        Name = name;
        this.change = change;
        this.describe = describe;
    }

    /// <summary>What to change on a device, or null to leave it alone.</summary>
    public Dictionary<string, object>? ChangesFor(SceneDevice d) =>
        change(d) is { } c && d.Features.Fit(c) is { Count: > 0 } fitted ? fitted : null;

    /// <summary>What it does to these devices ("Both ACs to 24 °C with Turbo"), or "" when it does nothing.</summary>
    /// <param name="music">Music sync can run.</param>
    public string Describe(IReadOnlyList<SceneDevice> devices, bool music)
    {
        string text = describe(devices, music);
        return text.Length == 0 ? "" : char.ToUpper(text[0]) + text[1..];
    }

    public static readonly IReadOnlyList<HomeScene> All =
    [
        new("Cool down",
            d => CanCool(d)
                ? new() { [Keys.Power] = true, [Keys.Mode] = ClimateModes.Cool, [Keys.TargetTemp] = 24, [Keys.Turbo] = true, [Keys.Quiet] = false }
                : null,
            (all, _) =>
            {
                var acs = all.Where(CanCool).ToList();
                return acs.Count == 0 ? "" : $"{Acs(acs.Count)} to 24 °C{(acs.Any(d => d.Features.Has(Keys.Turbo)) ? " with Turbo" : "")}";
            }),
        new("Movie",
            d => d.Kind == Kinds.Light ? Light(d, "Movie")
                : d.Kind == Kinds.Climate && d.State?.On == true && d.Features.Has(Keys.Quiet) ? new() { [Keys.Quiet] = true, [Keys.Turbo] = false } : null,
            (all, _) =>
            {
                var lights = Dimmable(all);
                int quiet = all.Count(d => d.Kind == Kinds.Climate && d.Features.Has(Keys.Quiet));
                string light = lights.Count == 0 ? "" : $"{(lights.Count == 1 ? "light" : "lights")} {(lights.Any(d => d.Features.Has(Keys.Colour)) ? "dim blue" : "dimmed")}";
                return Join(", ", light, quiet == 0 ? "" : quiet == 1 ? "running AC on Quiet" : "running ACs on Quiet");
            }),
        new("Sleep",
            d => d.Kind == Kinds.Light ? Light(d, "Night")
                : d.Kind == Kinds.Climate && d.Features.Has(Keys.TargetTemp)
                    ? new() { [Keys.Power] = true, [Keys.Sleep] = true, [Keys.TargetTemp] = 27, [Keys.Turbo] = false } : null,
            (all, _) =>
            {
                var acs = all.Where(d => d.Kind == Kinds.Climate && d.Features.Has(Keys.TargetTemp)).ToList();
                int lights = Dimmable(all).Count;
                string sleep = acs.Any(d => d.Features.Has(Keys.Sleep)) ? "on Sleep " : "";
                return Join(", ", lights == 0 ? "" : lights == 1 ? "night light" : "night lights",
                            acs.Count == 0 ? "" : $"{(acs.Count == 1 ? "AC" : "ACs")} {sleep}at 27 °C");
            }),
        new("All off",
            d => d.Kind is Kinds.Light or Kinds.Climate ? new() { [Keys.Power] = false } : null,
            (all, music) =>
            {
                int lights = all.Count(d => d.Kind == Kinds.Light), acs = all.Count(d => d.Kind == Kinds.Climate);
                var parts = new[] { lights == 0 ? "" : lights == 1 ? "light" : "lights", music ? "music sync" : "", acs == 0 ? "" : Acs(acs) }
                    .Where(p => p.Length > 0).ToList();
                return parts.Count == 0 ? ""
                     : (parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1]) + " off";
            }),
    ];

    static bool CanCool(SceneDevice d) => d.Kind == Kinds.Climate && d.Features.Has(Keys.TargetTemp)
        && d.Features.Find<ChoiceFeature>(Keys.Mode)?.Options.Any(o => o.Value == ClimateModes.Cool) == true;

    /// <summary>On/off lights stay as they are in the scenes that dim the rest.</summary>
    static List<SceneDevice> Dimmable(IReadOnlyList<SceneDevice> all) =>
        all.Where(d => d.Kind == Kinds.Light && d.Features.Has(Keys.Brightness)).ToList();

    static Dictionary<string, object>? Light(SceneDevice d, string scene) =>
        d.Features.Has(Keys.Brightness) ? LightMap.ToChanges(LightScenes.Command(scene), d.Features) : null;

    static string Acs(int n) => n switch { 1 => "the AC", 2 => "both ACs", _ => "the ACs" };

    static string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => p.Length > 0));
}
