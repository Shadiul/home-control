using System.Text.Json.Nodes;

namespace HomeControl.Core;

/// <summary>
/// One saved device. The driver's own details (keys, protocol version) are in its settings, which can hold
/// secrets: never log or show them.
/// </summary>
public sealed class DeviceRecord
{
    readonly object gate = new();
    readonly Dictionary<string, string> settings = [];

    /// <summary>The app's own ID for it: stays the same when the device is paired again or moves.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public required string Driver { get; init; }
    public required string Kind { get; init; }
    /// <summary>The brand's unique ID: a MAC address or device ID.</summary>
    public string HardwareId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Its IP address on the home network.</summary>
    public string Address { get; set; } = "";

    public string DisplayName => !string.IsNullOrWhiteSpace(Name) ? Name : Kind switch
    {
        Kinds.Light => "Light",
        Kinds.Climate => "Air conditioner",
        _ => "Device",
    };

    public string Get(string key, string fallback = "")
    {
        lock (gate) return settings.GetValueOrDefault(key, fallback);
    }

    public void Set(string key, string value)
    {
        lock (gate) settings[key] = value;
    }

    /// <summary>Takes over another record's ID, address and settings: it's the same device, paired again.</summary>
    public void TakeOver(DeviceRecord other)
    {
        Dictionary<string, string> theirs;
        lock (other.gate) theirs = new(other.settings);
        (HardwareId, Address) = (other.HardwareId, other.Address);
        lock (gate)
        {
            settings.Clear();
            foreach (var (k, v) in theirs) settings[k] = v;
        }
    }

    /// <summary>The value of one of the driver's <see cref="DetailField"/>s.</summary>
    public string GetDetail(string key) => key switch
    {
        DetailField.HardwareId => HardwareId,
        DetailField.Address => Address,
        _ => Get(key),
    };

    public void SetDetail(string key, string value)
    {
        if (key == DetailField.HardwareId) HardwareId = value;
        else if (key == DetailField.Address) Address = value;
        else Set(key, value);
    }

    public JsonObject ToJson()
    {
        var s = new JsonObject();
        lock (gate)
            foreach (var (k, v) in settings) s[k] = v;
        return new JsonObject
        {
            ["id"] = Id, ["driver"] = Driver, ["kind"] = Kind, ["hardware_id"] = HardwareId,
            ["name"] = Name, ["address"] = Address, ["settings"] = s,
        };
    }

    /// <summary>Reads one saved device, or null when it isn't one.</summary>
    public static DeviceRecord? FromJson(JsonObject o)
    {
        string Str(string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        if (Str("driver").Length == 0) return null;
        var r = new DeviceRecord
        {
            Id = Str("id") is { Length: > 0 } id ? id : Guid.NewGuid().ToString("N")[..12],
            Driver = Str("driver"), Kind = Str("kind") is { Length: > 0 } kind ? kind : Kinds.Other,
            HardwareId = Str("hardware_id"), Name = Str("name"), Address = Str("address"),
        };
        if (o["settings"] is JsonObject settings)
            foreach (var (k, node) in settings)
                if (node is JsonValue v && v.TryGetValue<string>(out var s)) r.Set(k, s);
        return r;
    }
}
