using System.Text.Json;
using SinifYonetim.Shared;

namespace SinifYonetim.TeacherServer.Services;

public sealed class TeacherConfig
{
    public int Port { get; set; } = ProtocolConstants.DefaultPort;
    public string RoomPin { get; set; } = ProtocolConstants.DefaultRoomPin;
    public string ServerName { get; set; } = Environment.MachineName;
    public List<string> SuspiciousKeywords { get; set; } = new(ProtocolConstants.DefaultSuspiciousKeywords);
    public bool AutoKillSuspicious { get; set; } = false;
}

public sealed class ConfigStore
{
    private readonly object _lock = new();
    private readonly string _configPath;
    private TeacherConfig _config;

    public ConfigStore(string? customConfigPath = null, int? portOverride = null, string? pinOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(customConfigPath))
        {
            _configPath = customConfigPath;
        }
        else
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SinifYonetim");
            Directory.CreateDirectory(dir);
            _configPath = Path.Combine(dir, "teacher-config.json");
        }

        _config = LoadInternal();

        var changed = false;
        if (portOverride is > 0 and <= 65535 && _config.Port != portOverride.Value)
        {
            _config.Port = portOverride.Value;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(pinOverride) && _config.RoomPin != pinOverride)
        {
            _config.RoomPin = pinOverride.Trim();
            changed = true;
        }
        if (changed)
            SaveInternal(_config);
    }

    public TeacherConfig GetSnapshot()
    {
        lock (_lock)
        {
            return new TeacherConfig
            {
                Port = _config.Port,
                RoomPin = _config.RoomPin,
                ServerName = _config.ServerName,
                SuspiciousKeywords = new List<string>(_config.SuspiciousKeywords),
                AutoKillSuspicious = _config.AutoKillSuspicious
            };
        }
    }

    public PolicyPayload GetPolicy()
    {
        lock (_lock)
        {
            return new PolicyPayload
            {
                SuspiciousKeywords = new List<string>(_config.SuspiciousKeywords),
                AutoKillSuspicious = _config.AutoKillSuspicious
            };
        }
    }

    public TeacherConfig UpdatePolicy(IEnumerable<string> keywords, bool autoKill)
    {
        lock (_lock)
        {
            _config.SuspiciousKeywords = keywords
                .Select(k => k?.Trim() ?? string.Empty)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _config.AutoKillSuspicious = autoKill;
            SaveInternal(_config);
            return GetSnapshot();
        }
    }

    public TeacherConfig UpdatePin(string newPin)
    {
        lock (_lock)
        {
            _config.RoomPin = newPin.Trim();
            SaveInternal(_config);
            return GetSnapshot();
        }
    }

    private TeacherConfig LoadInternal()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var cfg = JsonSerializer.Deserialize<TeacherConfig>(json, ProtocolConstants.JsonOptions);
                if (cfg is not null)
                {
                    cfg.SuspiciousKeywords ??= new List<string>(ProtocolConstants.DefaultSuspiciousKeywords);
                    if (string.IsNullOrWhiteSpace(cfg.RoomPin))
                        cfg.RoomPin = ProtocolConstants.DefaultRoomPin;
                    if (cfg.Port is <= 0 or > 65535)
                        cfg.Port = ProtocolConstants.DefaultPort;
                    if (string.IsNullOrWhiteSpace(cfg.ServerName))
                        cfg.ServerName = Environment.MachineName;
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall back to default config if corrupted
        }

        var def = new TeacherConfig();
        SaveInternal(def);
        return def;
    }

    private void SaveInternal(TeacherConfig cfg)
    {
        try
        {
            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions(ProtocolConstants.JsonOptions)
            {
                WriteIndented = true
            });
            File.WriteAllText(_configPath, json);
        }
        catch
        {
            // Ignore write failures in read-only environments
        }
    }
}
