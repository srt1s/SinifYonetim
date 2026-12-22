using System.Text.Json;
using System.Text.Json.Serialization;

namespace SinifYonetim.Shared;

public static class ProtocolConstants
{
    public const int DefaultPort = 8080;
    public const int DiscoveryUdpPort = 45123;
    public const string DefaultRoomPin = "1234";
    public const string DiscoveryMagicRequest = "SINIFYONETIM_DISCOVER_V1";
    public const string DiscoveryMagicResponsePrefix = "SINIFYONETIM_SERVER_V1|";
    public const string AppVersion = "1.0.0";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Critical Windows system processes and the agent itself that must never be killed.
    /// </summary>
    public static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "memory compression",
        "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsm",
        "svchost", "dwm", "fontdrvhost", "sihost", "ctfmon", "taskhostw",
        "runtimebroker", "audiodg", "spoolsv", "explorer", "searchindexer",
        "securityhealthservice", "msmpeng", "nissrv",
        "studentagent", "ogrenciistemci", "teacherserver", "ogretmenpaneli"
    };

    /// <summary>
    /// Default suspicious/distracting process keywords for a computer lab.
    /// </summary>
    public static readonly string[] DefaultSuspiciousKeywords =
    [
        "steam", "epicgameslauncher", "roblox", "valorant", "riotclient",
        "minecraft", "tlauncher", "leagueclient", "cs2", "bluestacks",
        "discord", "telegram",
        "cheatengine", "wireshark", "nmap", "processhacker",
        "utorrent", "qbittorrent", "bittorrent",
        "tor", "psiphon", "ultrasurf", "protonvpn", "openvpn", "hotspotshield",
        "anydesk", "teamviewer"
    ];
}

public static class MessageTypes
{
    // Student -> Teacher
    public const string Hello = "hello";
    public const string Heartbeat = "heartbeat";
    public const string ProcessList = "process_list";
    public const string CommandResult = "command_result";
    public const string SuspiciousAutoKilled = "suspicious_auto_killed";

    // Teacher -> Student
    public const string Welcome = "welcome";
    public const string AuthError = "auth_error";
    public const string SetStreamMode = "set_stream_mode";
    public const string RequestProcessList = "request_process_list";
    public const string KillProcess = "kill_process";
    public const string KillSuspicious = "kill_suspicious";
    public const string UpdatePolicy = "update_policy";
    public const string InputEvent = "input_event";
    public const string SetLockScreen = "set_lock_screen";
    public const string ShowAnnouncement = "show_announcement";
    public const string OpenUrl = "open_url";
    public const string Ping = "ping";
}

public sealed class Envelope
{
    public string Type { get; set; } = string.Empty;
    public JsonElement? Payload { get; set; }
}

public sealed class StudentHelloPayload
{
    public string StudentId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string MachineName { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public string AgentVersion { get; set; } = ProtocolConstants.AppVersion;
    public string RoomPin { get; set; } = string.Empty;
}

public sealed class WelcomePayload
{
    public string ServerName { get; set; } = string.Empty;
    public StreamModePayload StreamMode { get; set; } = new();
    public PolicyPayload Policy { get; set; } = new();
    public LockScreenPayload LockState { get; set; } = new();
}

public sealed class AuthErrorPayload
{
    public string Message { get; set; } = "Geçersiz sınıf PIN kodu.";
}

public sealed class StreamModePayload
{
    public string Mode { get; set; } = "grid"; // "grid", "focused", "paused"
    public int MaxWidth { get; set; } = 480;
    public int Quality { get; set; } = 55;
    public int Fps { get; set; } = 1;
}

public sealed class PolicyPayload
{
    public List<string> SuspiciousKeywords { get; set; } = new();
    public bool AutoKillSuspicious { get; set; }
}

public sealed class ProcessInfoDto
{
    public int Pid { get; set; }
    public string Name { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public double MemoryMb { get; set; }
    public bool HasWindow { get; set; }
    public string ExecutablePath { get; set; } = string.Empty;
    public bool IsProtected { get; set; }
    public bool IsSuspicious { get; set; }
    public string? MatchedRule { get; set; }
}

public sealed class ProcessListPayload
{
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<ProcessInfoDto> Processes { get; set; } = new();
}

public sealed class KillProcessPayload
{
    public int? Pid { get; set; }
    public string? ProcessName { get; set; }
    public bool KillTree { get; set; } = true;
}

public sealed class CommandResultPayload
{
    public string Command { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int AffectedCount { get; set; }
}

public sealed class SuspiciousAutoKilledPayload
{
    public string ProcessName { get; set; } = string.Empty;
    public int Pid { get; set; }
    public string MatchedRule { get; set; } = string.Empty;
}

public sealed class InputEventPayload
{
    /// <summary>
    /// mouse_move, mouse_down, mouse_up, mouse_wheel, key_down, key_up, text_input, shortcut
    /// </summary>
    public string Kind { get; set; } = string.Empty;
    /// <summary>Normalized X coordinate in [0.0, 1.0]</summary>
    public double X { get; set; }
    /// <summary>Normalized Y coordinate in [0.0, 1.0]</summary>
    public double Y { get; set; }
    /// <summary>0=left, 1=middle, 2=right</summary>
    public int Button { get; set; }
    /// <summary>Wheel delta (positive up, negative down)</summary>
    public int Delta { get; set; }
    /// <summary>Browser KeyboardEvent.code (e.g. KeyA, Enter, Backspace)</summary>
    public string? Code { get; set; }
    /// <summary>Browser KeyboardEvent.key</summary>
    public string? Key { get; set; }
    /// <summary>For text_input or shortcut names (e.g. "alt_tab", "win_d", "alt_f4")</summary>
    public string? Text { get; set; }
}

public sealed class LockScreenPayload
{
    public bool Locked { get; set; }
    public string Message { get; set; } = "Öğretmeniniz anlatım yapıyor. Lütfen tahtaya bakın.";
}

public sealed class AnnouncementPayload
{
    public string Title { get; set; } = "Öğretmen Duyurusu";
    public string Message { get; set; } = string.Empty;
}

public sealed class OpenUrlPayload
{
    public string Url { get; set; } = string.Empty;
}

public static class ProtocolSerializer
{
    public static string Serialize<T>(string type, T payload)
    {
        var payloadElement = JsonSerializer.SerializeToElement(payload, ProtocolConstants.JsonOptions);
        var env = new Envelope { Type = type, Payload = payloadElement };
        return JsonSerializer.Serialize(env, ProtocolConstants.JsonOptions);
    }

    public static string SerializeEmpty(string type)
    {
        var env = new Envelope { Type = type };
        return JsonSerializer.Serialize(env, ProtocolConstants.JsonOptions);
    }

    public static Envelope? DeserializeEnvelope(string json)
    {
        return JsonSerializer.Deserialize<Envelope>(json, ProtocolConstants.JsonOptions);
    }

    public static T? DeserializePayload<T>(Envelope env)
    {
        if (env.Payload is null)
            return default;
        return env.Payload.Value.Deserialize<T>(ProtocolConstants.JsonOptions);
    }

    /// <summary>
    /// Binary frame header: [0]=version(1), [1..4]=width LE, [5..8]=height LE, [9..]=jpeg bytes
    /// </summary>
    public static byte[] PackFrame(int width, int height, byte[] jpegBytes)
    {
        var buffer = new byte[9 + jpegBytes.Length];
        buffer[0] = 1;
        BitConverter.TryWriteBytes(buffer.AsSpan(1, 4), width);
        BitConverter.TryWriteBytes(buffer.AsSpan(5, 4), height);
        Buffer.BlockCopy(jpegBytes, 0, buffer, 9, jpegBytes.Length);
        return buffer;
    }

    public static bool TryUnpackFrame(ReadOnlySpan<byte> data, out int width, out int height, out byte[] jpegBytes)
    {
        width = 0;
        height = 0;
        jpegBytes = Array.Empty<byte>();
        if (data.Length <= 9 || data[0] != 1)
            return false;
        width = BitConverter.ToInt32(data.Slice(1, 4));
        height = BitConverter.ToInt32(data.Slice(5, 4));
        jpegBytes = data.Slice(9).ToArray();
        return true;
    }

    public static string? MatchSuspiciousRule(string processName, string windowTitle, IEnumerable<string> keywords)
    {
        foreach (var raw in keywords)
        {
            var kw = raw?.Trim();
            if (string.IsNullOrEmpty(kw))
                continue;
            if (!string.IsNullOrEmpty(processName) &&
                processName.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return kw;
            }
            if (!string.IsNullOrEmpty(windowTitle) &&
                windowTitle.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return kw;
            }
        }
        return null;
    }

    public static bool IsProtectedProcess(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return true;
        var clean = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;
        return ProtocolConstants.ProtectedProcesses.Contains(clean);
    }
}
