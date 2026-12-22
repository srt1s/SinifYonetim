using System.Text.Json;
using SinifYonetim.Shared;

namespace SinifYonetim.StudentAgent;

public sealed class AgentConfig
{
    public string StudentId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = Environment.MachineName;
    public string TeacherHost { get; set; } = string.Empty;
    public int TeacherPort { get; set; } = ProtocolConstants.DefaultPort;
    public string RoomPin { get; set; } = ProtocolConstants.DefaultRoomPin;
    public bool AutoDiscover { get; set; } = true;
}

public sealed class AgentConfigStore
{
    private readonly object _lock = new();
    private readonly string _configPath;
    private AgentConfig _config;

    public AgentConfigStore(
        string? customConfigPath = null,
        string? hostOverride = null,
        int? portOverride = null,
        string? pinOverride = null,
        string? nameOverride = null,
        string? studentIdOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(customConfigPath))
        {
            _configPath = customConfigPath;
        }
        else
        {
            // Check portable config next to exe first (great for lab rollout!)
            var portablePath = Path.Combine(AppContext.BaseDirectory, "student-config.json");
            if (File.Exists(portablePath))
            {
                _configPath = portablePath;
            }
            else
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "SinifYonetim");
                Directory.CreateDirectory(dir);
                _configPath = Path.Combine(dir, "student-config.json");
            }
        }

        _config = LoadInternal();

        var changed = false;
        if (!string.IsNullOrWhiteSpace(hostOverride))
        {
            _config.TeacherHost = hostOverride.Trim();
            _config.AutoDiscover = false;
            changed = true;
        }
        if (portOverride is > 0 and <= 65535)
        {
            _config.TeacherPort = portOverride.Value;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(pinOverride))
        {
            _config.RoomPin = pinOverride.Trim();
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(nameOverride))
        {
            _config.DisplayName = nameOverride.Trim();
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(studentIdOverride))
        {
            _config.StudentId = studentIdOverride.Trim();
            changed = true;
        }

        if (changed && string.IsNullOrWhiteSpace(customConfigPath))
        {
            // Don't overwrite user's persisted config when running with CLI overrides unless custom config was given
        }
        else if (changed)
        {
            SaveInternal(_config);
        }
    }

    public AgentConfig GetSnapshot()
    {
        lock (_lock)
        {
            return new AgentConfig
            {
                StudentId = _config.StudentId,
                DisplayName = _config.DisplayName,
                TeacherHost = _config.TeacherHost,
                TeacherPort = _config.TeacherPort,
                RoomPin = _config.RoomPin,
                AutoDiscover = _config.AutoDiscover
            };
        }
    }

    public void Update(AgentConfig updated)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(updated.StudentId))
                updated.StudentId = _config.StudentId;
            if (string.IsNullOrWhiteSpace(updated.DisplayName))
                updated.DisplayName = Environment.MachineName;
            if (updated.TeacherPort is <= 0 or > 65535)
                updated.TeacherPort = ProtocolConstants.DefaultPort;
            _config = updated;
            SaveInternal(_config);
        }
    }

    private AgentConfig LoadInternal()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var cfg = JsonSerializer.Deserialize<AgentConfig>(json, ProtocolConstants.JsonOptions);
                if (cfg is not null)
                {
                    if (string.IsNullOrWhiteSpace(cfg.StudentId))
                        cfg.StudentId = $"{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..8]}";
                    if (string.IsNullOrWhiteSpace(cfg.DisplayName))
                        cfg.DisplayName = Environment.MachineName;
                    if (cfg.TeacherPort is <= 0 or > 65535)
                        cfg.TeacherPort = ProtocolConstants.DefaultPort;
                    if (string.IsNullOrWhiteSpace(cfg.RoomPin))
                        cfg.RoomPin = ProtocolConstants.DefaultRoomPin;
                    return cfg;
                }
            }
        }
        catch { }

        var def = new AgentConfig
        {
            StudentId = $"{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..8]}",
            DisplayName = Environment.MachineName,
            TeacherHost = string.Empty,
            TeacherPort = ProtocolConstants.DefaultPort,
            RoomPin = ProtocolConstants.DefaultRoomPin,
            AutoDiscover = true
        };
        SaveInternal(def);
        return def;
    }

    private void SaveInternal(AgentConfig cfg)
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
        catch { }
    }
}
