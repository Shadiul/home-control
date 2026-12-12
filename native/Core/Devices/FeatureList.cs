namespace HomeControl.Core;

/// <summary>Looking things up in a device's features, and fitting changes to them.</summary>
public static class FeatureList
{
    public static bool Has(this IReadOnlyList<Feature> features, string key) => features.Any(f => f.Key == key);

    public static T? Find<T>(this IReadOnlyList<Feature> features, string key) where T : Feature =>
        features.OfType<T>().FirstOrDefault(f => f.Key == key);

    /// <summary>
    /// The changes as this device can take them: features it doesn't have and options it doesn't know are left out,
    /// numbers are kept in range, and toggles that exclude each other are switched off.
    /// </summary>
    public static Dictionary<string, object> Fit(this IReadOnlyList<Feature> features, IReadOnlyDictionary<string, object> changes)
    {
        var fitted = new Dictionary<string, object>();
        foreach (var f in features)
        {
            if (!changes.TryGetValue(f.Key, out var value)) continue;
            switch (f)
            {
                case ToggleFeature when value is bool:
                case ColourFeature when value is HueSat:
                case ChoiceFeature c when value is string option && c.Options.Any(o => o.Value == option):
                    fitted[f.Key] = value;
                    break;
                case RangeFeature r when value is int n:
                    int step = Math.Max(1, r.Step);
                    fitted[f.Key] = Math.Clamp(r.Min + (int)Math.Round((n - r.Min) / (double)step) * step, r.Min, r.Max);
                    break;
            }
        }
        foreach (var f in features)
            if (fitted.TryGetValue(f.Key, out var on) && on is true)
                foreach (var other in f.TurnsOff)
                    if (features.Has(other) && !changes.ContainsKey(other)) fitted[other] = false;
        return fitted;
    }

    /// <summary>"Cool and Heat", for a feature that only works in some modes; "" when it works in all of them.</summary>
    public static string ModeNames(this IReadOnlyList<Feature> features, Feature f)
    {
        if (f.OnlyInModes == null) return "";
        var names = (features.Find<ChoiceFeature>(Keys.Mode)?.Options ?? []).Where(o => f.OnlyInModes.Contains(o.Value)).Select(o => o.Name).ToList();
        return names.Count < 2 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }
}
