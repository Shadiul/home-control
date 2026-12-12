using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeControl.Core;

public static class AppInfo
{
    public const string Name = "Home Control";
    public const string ExeName = "HomeControl.exe";
    /// <summary>The app's name before version 2.2.</summary>
    public const string OldName = "LED Control";

    /// <summary>Which sample devices the demo has: "few", "many" or "none" (<c>--devices many</c>).</summary>
    public static string DemoDevices { get; set; } = "few";

    /// <summary>Running with <c>--demo</c>: simulated devices, and the real settings are left alone.</summary>
    public static bool Demo { get; set; }

    public static string Version
    {
        get
        {
            var v = typeof(AppInfo).Assembly.GetName().Version;
            return v == null ? "2.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static readonly string ConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
    public static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

    /// <summary>Moves settings from %APPDATA%\LED Control (the old name) the first time the renamed app runs.</summary>
    public static void MoveOldSettings()
    {
        string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), OldName);
        if (!Directory.Exists(old) || File.Exists(ConfigPath)) return;
        try
        {
            if (!Directory.Exists(ConfigDir))
            {
                Directory.Move(old, ConfigDir);
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the folder is in use: copy the settings file instead
        }
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.Copy(Path.Combine(old, "config.json"), ConfigPath);
        }
        catch (Exception)
        {
            // nothing to move
        }
    }
}

public sealed class CloudConfig
{
    public string Region { get; set; } = "eu";
    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public CloudConfig Clone() => (CloudConfig)MemberwiseClone();
}

public sealed class MusicPrefs
{
    public static readonly string[] Styles = ["pulse", "spectrum", "beat", "party"];
    public static readonly int[] Speeds = [10, 15, 20, 25];
    public const string SystemSource = "system";

    public string Style { get; set; } = "spectrum";
    public int Sensitivity { get; set; } = 55;
    public int Hue { get; set; } = 280;
    public int Fps { get; set; } = 20;
    public string Source { get; set; } = SystemSource;
    /// <summary>The ID of the light that follows the music, or "" for the first one that can.</summary>
    public string Light { get; set; } = "";
}

public sealed class UpdatePrefs
{
    /// <summary>Look for a new release once a day.</summary>
    public bool Auto { get; set; } = true;
    /// <summary>The release whose notice the user closed.</summary>
    public string Dismissed { get; set; } = "";
    /// <summary>The version that ran last, to notice an update.</summary>
    public string LastVersion { get; set; } = "";
}

/// <summary>
/// Settings in %APPDATA%\Home Control\config.json (the same layout earlier versions used under "LED Control").
/// Values are read defensively, and keys this version doesn't know are kept when saving.
/// </summary>
public sealed class AppConfig
{
    /// <summary>local (home network only) | auto (home network, then Tuya Cloud) | cloud</summary>
    public string Connection { get; set; } = "local";
    /// <summary>Every saved device, of any brand.</summary>
    public List<DeviceRecord> Devices { get; set; } = [];
    public CloudConfig Cloud { get; set; } = new();
    public string Theme { get; set; } = "auto"; // auto | light | dark
    public bool CloseToTray { get; set; } = true;
    public MusicPrefs Music { get; set; } = new();
    public UpdatePrefs Updates { get; set; } = new();

    JsonObject root = new();
    static readonly object FileGate = new();

    /// <summary>Why the settings file couldn't be read at start-up, or null. Saving is refused while it's set.</summary>
    public string? LoadError { get; private set; }

    /// <summary>The settings came from the file (false on a first run, before anything is saved).</summary>
    public bool LoadedFromFile { get; private set; }

    /// <summary>Demo mode's sample settings (see <see cref="Demo"/>): kept in memory, never saved.</summary>
    public bool IsDemo { get; init; }

    public static AppConfig Load()
    {
        var cfg = new AppConfig();
        // A file that's briefly busy (antivirus, a sync tool, another copy saving) gets a few more tries.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (!File.Exists(AppInfo.ConfigPath)) break; // first run: start from defaults
                if (JsonNode.Parse(File.ReadAllText(AppInfo.ConfigPath)) is JsonObject r)
                {
                    cfg.root = r;
                    cfg.LoadedFromFile = true;
                    cfg.LoadError = null;
                }
                else cfg.LoadError = "the file isn't a settings object";
                break;
            }
            catch (System.Text.Json.JsonException e)
            {
                cfg.LoadError = "the file isn't valid JSON: " + e.Message;
                break;
            }
            catch (Exception e)
            {
                cfg.LoadError = $"{e.GetType().Name}: {e.Message}";
                Thread.Sleep(200);
            }
        }
        cfg.Read();
        return cfg;
    }

    /// <summary>Settings from a file's text (Load does this with the real file).</summary>
    public static AppConfig Parse(string json)
    {
        var cfg = new AppConfig { root = (JsonObject)JsonNode.Parse(json)!, LoadedFromFile = true };
        cfg.Read();
        return cfg;
    }

    void Read()
    {
        var r0 = root;
        // The cloud is only used when it was chosen. A file without the setting is from when Automatic was the default.
        Connection = OneOf(Str(r0, "connection", LoadedFromFile ? "auto" : "local"), "local", "auto", "cloud");

        Devices = r0["devices"] is JsonArray saved
            ? saved.OfType<JsonObject>().Select(DeviceRecord.FromJson).OfType<DeviceRecord>().ToList()
            : OldDevices(r0);

        var c = r0["cloud"] as JsonObject;
        Cloud.Region = Str(c, "region", "eu");
        Cloud.ApiKey = Str(c, "api_key", "");
        Cloud.ApiSecret = Str(c, "api_secret", "");

        var a = r0["app"] as JsonObject;
        Theme = OneOf(Str(a, "theme", "auto"), "auto", "light", "dark");
        CloseToTray = Bool(a, "close_to_tray", true);

        var m = a?["music"] as JsonObject;
        Music.Style = OneOf(Str(m, "style", "spectrum"), "spectrum", MusicPrefs.Styles);
        Music.Sensitivity = Math.Clamp(Int(m, "sensitivity", 55), 0, 100);
        Music.Hue = ((Int(m, "hue", 280) % 360) + 360) % 360;
        int fps = Int(m, "fps", 20);
        Music.Fps = MusicPrefs.Speeds.Contains(fps) ? fps : 20;
        Music.Source = Str(m, "source", MusicPrefs.SystemSource);
        Music.Light = Str(m, "light", "");

        var u = a?["updates"] as JsonObject;
        Updates.Auto = Bool(u, "auto", true);
        Updates.Dismissed = Str(u, "dismissed", "");
        Updates.LastVersion = Str(u, "last_version", "");
    }

    /// <summary>
    /// The devices in a file from before 2.6, which had one light ("device") and a list of Gree units ("acs").
    /// Those sections stay in the file as they were, so an older version still opens with them.
    /// </summary>
    static List<DeviceRecord> OldDevices(JsonObject r0)
    {
        var list = new List<DeviceRecord>();
        if (r0["device"] is JsonObject d && (Str(d, "id", "").Length > 0 || Str(d, "key", "").Length > 0))
        {
            var light = new DeviceRecord
            {
                Driver = TuyaDriver.DriverId, Kind = Kinds.Light,
                HardwareId = Str(d, "id", ""), Name = Str(d, "name", ""), Address = Str(d, "ip", ""),
            };
            light.Set("version", Str(d, "version", "3.5"));
            light.Set("key", Str(d, "key", ""));
            list.Add(light);
        }
        if (r0["acs"] is JsonArray acs)
            foreach (var item in acs.OfType<JsonObject>())
            {
                string mac = Str(item, "mac", ""), ip = Str(item, "ip", "");
                if (mac.Length > 0 && ip.Length > 0 && list.All(x => x.HardwareId != mac))
                    list.Add(GreeDriver.NewRecord(Str(item, "name", ""), ip, mac, Str(item, "key", ""), Str(item, "enc", "ecb") == "gcm"));
            }
        return list;
    }

    public void Save()
    {
        if (IsDemo) return; // demo changes last until the app closes
        // Never replace a settings file this copy couldn't read: it would lose the keys in it.
        if (LoadError != null)
            throw new InvalidOperationException(
                $"Not saved: the settings file couldn't be read when Home Control started ({LoadError}). Quit Home Control and open it again.");
        if (!LoadedFromFile && File.Exists(AppInfo.ConfigPath))
            throw new InvalidOperationException(
                "Not saved: a settings file appeared after Home Control started without one. Quit Home Control and open it again.");

        string text = ToText();
        lock (FileGate)
        {
            Directory.CreateDirectory(AppInfo.ConfigDir);
            var tmp = AppInfo.ConfigPath + ".tmp";
            File.WriteAllText(tmp, text);
            File.Move(tmp, AppInfo.ConfigPath, overwrite: true); // atomic replace: never half a file
        }
        LoadedFromFile = true;
    }

    /// <summary>The settings as they're saved.</summary>
    public string ToText()
    {
        root["connection"] = Connection;
        root["devices"] = new JsonArray([.. Devices.Select(d => (JsonNode)d.ToJson())]);
        var c = Section(root, "cloud");
        c["region"] = Cloud.Region; c["api_key"] = Cloud.ApiKey; c["api_secret"] = Cloud.ApiSecret;
        var a = Section(root, "app");
        a["theme"] = Theme; a["close_to_tray"] = CloseToTray;
        var m = Section(a, "music");
        m["style"] = Music.Style; m["sensitivity"] = Music.Sensitivity; m["hue"] = Music.Hue;
        m["fps"] = Music.Fps; m["source"] = Music.Source; m["light"] = Music.Light;
        var u = Section(a, "updates");
        u["auto"] = Updates.Auto; u["dismissed"] = Updates.Dismissed; u["last_version"] = Updates.LastVersion;
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    static JsonObject Section(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject o) return o;
        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    static string Str(JsonObject? o, string k, string def) =>
        o?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : def;

    static int Int(JsonObject? o, string k, int def)
    {
        if (o?[k] is not JsonValue v) return def;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<double>(out var f)) return (int)Math.Round(f);
        return def;
    }

    static bool Bool(JsonObject? o, string k, bool def) =>
        o?[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : def;

    static string OneOf(string value, string def, params string[] allowed) =>
        allowed.Contains(value) ? value : def;
}
