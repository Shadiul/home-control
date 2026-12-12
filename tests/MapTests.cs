using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

public class MapTests
{
    public static TheoryData<string, int> GreeValues()
    {
        var d = new TheoryData<string, int>();
        foreach (var key in new[] { "Pow", "Tur", "SwhSlp", "Lig", "Health", "Blo" }) { d.Add(key, 0); d.Add(key, 1); }
        d.Add("Quiet", 0); d.Add("Quiet", 2);
        for (int i = 0; i <= 4; i++) d.Add("Mod", i);
        for (int i = 16; i <= 30; i++) d.Add("SetTem", i);
        for (int i = 0; i <= 5; i++) d.Add("WdSpd", i);
        for (int i = 0; i <= 11; i++) { d.Add("SwUpDn", i); d.Add("SwingLfRig", i); }
        d.Add("TemSen", 66);
        return d;
    }

    [Theory, MemberData(nameof(GreeValues))]
    public void Every_air_conditioner_setting_survives_the_round_trip(string key, int value)
    {
        var back = AcMap.ToGree(AcMap.ToValues(new Dictionary<string, int> { [key] = value }));
        Assert.Equal(value, back[key]);
        Assert.Equal(key == "SetTem" ? 2 : 1, back.Count); // a temperature also says it's in Celsius
    }

    [Fact]
    public void Air_conditioner_values_are_ones_its_features_allow()
    {
        var byKey = GreeAirConditioner.AllFeatures.ToDictionary(f => f.Key);
        foreach (var row in GreeValues())
        {
            var (key, value) = ((string)row[0], (int)row[1]);
            foreach (var (k, v) in AcMap.ToValues(new Dictionary<string, int> { [key] = value }))
                Assert.True(byKey[k] switch
                {
                    ToggleFeature => v is bool,
                    ChoiceFeature c => c.Options.Any(o => o.Value == (string)v),
                    RangeFeature r => v is int n && n >= r.Min && n <= r.Max,
                    SensorFeature => v is int,
                    _ => false,
                }, $"{key}={value} became {k}={v}");
        }
    }

    [Fact]
    public void Light_commands_survive_the_round_trip()
    {
        foreach (var c in new[] { LightCommand.Power(true), LightCommand.Power(false), LightCommand.White(35, 0), LightCommand.Colour(230, 85, 15) })
            Assert.Equal(c, LightMap.ToCommand(LightMap.ToChanges(c), null));
    }

    static DeviceState Light(string mode) => new(new Dictionary<string, object>
    {
        [Keys.Power] = true, [Keys.LightMode] = mode, [Keys.Brightness] = 40, [Keys.WhiteTemp] = 25, [Keys.Colour] = new HueSat(200, 90),
    });

    static LightCommand Change(string mode, params (string Key, object Value)[] changes) =>
        LightMap.ToCommand(changes.ToDictionary(c => c.Key, c => c.Value), Light(mode));

    [Fact]
    public void One_changed_feature_keeps_the_rest_of_the_light()
    {
        Assert.Equal(LightCommand.White(80, 25), Change("white", (Keys.Brightness, 80)));
        Assert.Equal(LightCommand.Colour(200, 90, 80), Change("colour", (Keys.Brightness, 80)));
        Assert.Equal(LightCommand.White(40, 60), Change("colour", (Keys.WhiteTemp, 60)));
        Assert.Equal(LightCommand.Colour(10, 20, 40), Change("white", (Keys.Colour, new HueSat(10, 20))));
        Assert.Equal(LightCommand.White(40, 25), Change("colour", (Keys.LightMode, "white")));
        Assert.Equal(LightCommand.Power(true), Change("white", (Keys.Power, true)));
    }

    [Fact]
    public void Turning_off_wins() =>
        Assert.Equal(LightCommand.Power(false), Change("white", (Keys.Brightness, 80), (Keys.Power, false)));
}
