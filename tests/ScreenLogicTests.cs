using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

/// <summary>What the screens decide from a device's features: fitting changes, scenes and wording.</summary>
public class ScreenLogicTests
{
    static readonly DeviceHub Many = new(Demo.Config("many"), Drivers.All(Demo.Config("many")), a => a(), _ => { });

    static SceneDevice Of(IReadOnlyList<Feature> features, string kind, params (string, object)[] state) =>
        new(kind, features, new DeviceState(state.ToDictionary(s => s.Item1, s => s.Item2)));

    static SceneDevice Sample(string name)
    {
        var s = Many.Sessions.First(s => s.Name == name);
        return new(s.Kind, s.Features, new DeviceState(new Dictionary<string, object> { [Keys.Power] = true }));
    }

    static SceneDevice Tuya => Of(TuyaLight.AllFeatures, Kinds.Light, (Keys.Power, true));
    static SceneDevice Gree(bool on = true) => Of(GreeAirConditioner.AllFeatures, Kinds.Climate, (Keys.Power, on));

    static HomeScene Scene(string name) => HomeScene.All.First(s => s.Name == name);

    static Dictionary<string, object> D(params (string, object)[] c) => c.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void Changes_are_fitted_to_what_a_device_can_do()
    {
        IReadOnlyList<Feature> f =
        [
            new ToggleFeature(Keys.Power, "Power"), new RangeFeature(Keys.TargetTemp, "Temperature", 18, 28, Step: 2),
            new ChoiceFeature(Keys.Mode, "Mode", [new("cool", "Cool")]), new SensorFeature(Keys.RoomTemp, "Room"),
        ];
        Assert.Equal(D((Keys.Power, true), (Keys.TargetTemp, 28), (Keys.Mode, "cool")),
            f.Fit(D((Keys.Power, true), (Keys.TargetTemp, 99), (Keys.Mode, "cool"), (Keys.RoomTemp, 5), (Keys.Turbo, true))));
        Assert.Equal(D((Keys.TargetTemp, 22)), f.Fit(D((Keys.TargetTemp, 21), (Keys.Mode, "dry"), (Keys.Power, "yes"))));
    }

    [Fact]
    public void Turbo_and_quiet_switch_each_other_off()
    {
        var f = GreeAirConditioner.AllFeatures;
        Assert.Equal(D((Keys.Turbo, true), (Keys.Quiet, false)), f.Fit(D((Keys.Turbo, true))));
        Assert.Equal(D((Keys.Turbo, false)), f.Fit(D((Keys.Turbo, false))));
        Assert.Equal("Cool and Heat", f.ModeNames(f.Find<ToggleFeature>(Keys.Turbo)!));
        Assert.False(f.Find<ToggleFeature>(Keys.Turbo)!.WorksIn(new DeviceState(D((Keys.Mode, "fan")))));
    }

    [Fact]
    public void Lights_without_colour_get_a_warm_white_as_bright()
    {
        var night = LightScenes.Command("Night");
        Assert.Equal(D((Keys.Power, true), (Keys.Brightness, 4)), LightMap.ToChanges(night, Sample("Hallway").Features));
        Assert.Equal(D((Keys.Power, true)), LightMap.ToChanges(night, Sample("Porch").Features));
        Assert.Equal(LightMap.ToChanges(night), LightMap.ToChanges(night, TuyaLight.AllFeatures));
        Assert.Equal(6, LightScenes.For(TuyaLight.AllFeatures).Count);
        Assert.Equal(["Bright", "Reading", "Relax"], LightScenes.For(Sample("Hallway").Features).Select(s => s.Name));
        Assert.Equal(["Night", "Movie", "Party"], LightScenes.For(Sample("TV strip").Features).Select(s => s.Name));
        Assert.Empty(LightScenes.For(Sample("Porch").Features));
    }

    [Fact]
    public void House_scenes_say_what_they_do()
    {
        string[] Say(params SceneDevice[] d) => [.. HomeScene.All.Select(s => s.Describe(d, music: d.Any(x => x.Kind == Kinds.Light)))];
        Assert.Equal(["Both ACs to 24 °C with Turbo", "Light dim blue, running ACs on Quiet", "Night light, ACs on Sleep at 27 °C", "Light, music sync and both ACs off"],
            Say(Tuya, Gree(), Gree()));
        Assert.Equal(["", "Light dim blue", "Night light", "Light and music sync off"], Say(Tuya));
        Assert.Equal(["The AC to 24 °C with Turbo", "Running AC on Quiet", "AC on Sleep at 27 °C", "The AC off"], Say(Gree()));
        Assert.Equal(["", "", "", ""], Say(Sample("Coffee machine")));
    }

    [Fact]
    public void House_scenes_change_only_what_they_should()
    {
        Assert.Equal(D((Keys.Power, true), (Keys.Mode, "cool"), (Keys.TargetTemp, 24), (Keys.Turbo, true), (Keys.Quiet, false)), Scene("Cool down").ChangesFor(Gree(false)));
        Assert.Equal(D((Keys.Power, true), (Keys.Mode, "cool"), (Keys.TargetTemp, 24), (Keys.Quiet, false)), Scene("Cool down").ChangesFor(Sample("Study")));
        Assert.Equal(D((Keys.Quiet, true), (Keys.Turbo, false)), Scene("Movie").ChangesFor(Gree()));
        Assert.Null(Scene("Movie").ChangesFor(Gree(on: false)));
        Assert.Null(Scene("Sleep").ChangesFor(Sample("Porch")));
        Assert.Equal(D((Keys.Power, false)), Scene("All off").ChangesFor(Sample("Porch")));
        foreach (var s in HomeScene.All)
            foreach (var other in new[] { "Coffee machine", "Air purifier", "Balcony" })
                Assert.Null(s.ChangesFor(Sample(other))); // a plug may be running a fridge
    }

    [Theory]
    [InlineData(false, "cool", 24, "Off", "off")]
    [InlineData(true, "cool", 24, "Cooling to 24 °C", "cooling")]
    [InlineData(true, "dry", 24, "Drying the air", "drying")]
    [InlineData(true, "auto", 22, "Auto · 22 °C", "auto")]
    [InlineData(true, "", 22, "On · 22 °C", "on")]
    [InlineData(true, "eco", null, "Eco", "eco")]
    public void Air_conditioners_are_described_in_words(bool on, string mode, int? target, string text, string doing)
    {
        var values = D((Keys.Power, on));
        if (mode.Length > 0) values[Keys.Mode] = mode;
        if (target is { } t) values[Keys.TargetTemp] = t;
        var c = new ClimateState(new DeviceState(values));
        Assert.Equal((text, doing), (c.Describe(), c.Doing));
    }

    [Fact]
    public void Light_scenes_recognise_the_light_they_set()
    {
        foreach (var name in new[] { "Hallway", "TV strip" })
            foreach (var scene in LightScenes.For(Sample(name).Features))
            {
                var after = new DeviceState(D((Keys.Power, true), (Keys.Brightness, 50))).With(LightMap.ToChanges(scene.Command, Sample(name).Features));
                Assert.True(scene.Matches(LightMap.FromDevice(after), Sample(name).Features), $"{scene.Name} on {name}");
            }
    }

    [Fact]
    public void Tuya_details_are_checked_before_saving()
    {
        var fields = new TuyaDriver(new AppConfig()).Details.ToDictionary(f => f.Key);
        Assert.Null(fields[DetailField.Address].Check("192.168.1.5"));
        Assert.NotNull(fields[DetailField.Address].Check("5"));
        Assert.NotNull(fields[DetailField.Address].Check("somewhere"));
        Assert.NotNull(fields[DetailField.HardwareId].Check(""));
        Assert.Null(fields["key"].Check("")); // keeps the saved one
        Assert.NotNull(fields["key"].Check("short"));
        Assert.True(fields["key"].Secret);

        var r = new DeviceRecord { Driver = "tuya", Kind = Kinds.Light };
        foreach (var f in fields.Keys) r.SetDetail(f, "v-" + f);
        Assert.Equal(("v-hardware_id", "v-address", "v-key"), (r.HardwareId, r.Address, r.Get("key")));
        Assert.All(fields.Keys, f => Assert.Equal("v-" + f, r.GetDetail(f)));
    }

    [Fact]
    public void Changes_to_a_device_are_announced_first_so_music_sync_can_step_aside() => UiThread.Run(async ui =>
    {
        var driver = new FakeDriver();
        using var s = new DeviceSession(driver.Record("a"), driver, ui.Post);
        int asked = 0;
        s.Changing += () => asked++;
        s.Set("unknown", true);
        Assert.Equal((0, 0), (asked, driver.Links["a"].Sent.Count)); // it can't do that, so nothing happens
        s.TogglePower();
        Assert.Equal((1, true), (asked, s.Shown!.On));
        for (int i = 0; i < 100 && s.Busy; i++) await Task.Delay(10);
        Assert.Single(driver.Links["a"].Sent);
    });
}
