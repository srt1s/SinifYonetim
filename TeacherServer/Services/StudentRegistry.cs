using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using SinifYonetim.Shared;

namespace SinifYonetim.TeacherServer.Services;

public sealed class StudentSummaryDto
{
    public string StudentId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string MachineName { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public string AgentVersion { get; set; } = string.Empty;
    public DateTimeOffset ConnectedAtUtc { get; set; }
    public DateTimeOffset LastSeenUtc { get; set; }
    public bool IsLocked { get; set; }
    public string StreamMode { get; set; } = "grid";
    public int ProcessCount { get; set; }
    public int SuspiciousCount { get; set; }
    public List<string> SuspiciousNames { get; set; } = new();
    public bool HasFrame { get; set; }
}

public sealed class ActivityLogEntry
{
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public string Level { get; set; } = "info"; // info, warn, danger, success
    public string Source { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public sealed class StudentSession
{
    public string StudentId { get; }
    public string DisplayName { get; set; }
    public string MachineName { get; set; }
    public string UserName { get; set; }
    public string IpAddress { get; set; }
    public string OsVersion { get; set; }
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public string AgentVersion { get; set; }
    public DateTimeOffset ConnectedAtUtc { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public bool IsLocked { get; set; }
    public string StreamMode { get; set; } = "grid";

    public WebSocket Socket { get; }
    public SemaphoreSlim SendLock { get; } = new(1, 1);

    private readonly object _dataLock = new();
    private byte[]? _latestFrame;
    private int _frameWidth;
    private int _frameHeight;
    private List<ProcessInfoDto> _processes = new();

    public StudentSession(StudentHelloPayload hello, string ipAddress, WebSocket socket)
    {
        StudentId = hello.StudentId;
        DisplayName = string.IsNullOrWhiteSpace(hello.DisplayName) ? hello.MachineName : hello.DisplayName;
        MachineName = hello.MachineName;
        UserName = hello.UserName;
        IpAddress = ipAddress;
        OsVersion = hello.OsVersion;
        ScreenWidth = hello.ScreenWidth;
        ScreenHeight = hello.ScreenHeight;
        AgentVersion = hello.AgentVersion;
        Socket = socket;
    }

    public void UpdateFrame(int width, int height, byte[] jpegBytes)
    {
        lock (_dataLock)
        {
            _frameWidth = width;
            _frameHeight = height;
            _latestFrame = jpegBytes;
            LastSeenUtc = DateTimeOffset.UtcNow;
        }
    }

    public (byte[]? Jpeg, int Width, int Height) GetLatestFrame()
    {
        lock (_dataLock)
        {
            return (_latestFrame, _frameWidth, _frameHeight);
        }
    }

    public void UpdateProcesses(List<ProcessInfoDto> processes)
    {
        lock (_dataLock)
        {
            _processes = processes;
            LastSeenUtc = DateTimeOffset.UtcNow;
        }
    }

    public List<ProcessInfoDto> GetProcesses()
    {
        lock (_dataLock)
        {
            return new List<ProcessInfoDto>(_processes);
        }
    }

    public StudentSummaryDto ToSummary()
    {
        lock (_dataLock)
        {
            var suspicious = _processes.Where(p => p.IsSuspicious).ToList();
            return new StudentSummaryDto
            {
                StudentId = StudentId,
                DisplayName = DisplayName,
                MachineName = MachineName,
                UserName = UserName,
                IpAddress = IpAddress,
                OsVersion = OsVersion,
                ScreenWidth = ScreenWidth,
                ScreenHeight = ScreenHeight,
                AgentVersion = AgentVersion,
                ConnectedAtUtc = ConnectedAtUtc,
                LastSeenUtc = LastSeenUtc,
                IsLocked = IsLocked,
                StreamMode = StreamMode,
                ProcessCount = _processes.Count,
                SuspiciousCount = suspicious.Count,
                SuspiciousNames = suspicious.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList(),
                HasFrame = _latestFrame is { Length: > 0 }
            };
        }
    }
}

public sealed class StudentRegistry
{
    private readonly ConcurrentDictionary<string, StudentSession> _students = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<ActivityLogEntry> _logs = new();
    private string? _focusedStudentId;
    private readonly object _focusLock = new();

    public event Action<StudentSummaryDto>? OnStudentUpdated;
    public event Action<string>? OnStudentRemoved;
    public event Action<string, int, int, byte[]>? OnFrameReceived;
    public event Action<string, List<ProcessInfoDto>>? OnProcessesUpdated;
    public event Action<ActivityLogEntry>? OnLogAdded;

    public int Count => _students.Count;

    public int TotalSuspiciousStudents => _students.Values.Count(s => s.ToSummary().SuspiciousCount > 0);

    public StudentSession RegisterOrReplace(StudentHelloPayload hello, string ipAddress, WebSocket socket)
    {
        var session = new StudentSession(hello, ipAddress, socket);
        if (_students.TryGetValue(session.StudentId, out var existing))
        {
            try
            {
                if (existing.Socket.State == WebSocketState.Open)
                {
                    _ = existing.Socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Replaced by new session", CancellationToken.None);
                }
            }
            catch { }
        }
        _students[session.StudentId] = session;
        AddLog("success", session.DisplayName, $"Bağlandı ({ipAddress} - {session.MachineName})");
        OnStudentUpdated?.Invoke(session.ToSummary());
        return session;
    }

    public void Unregister(string studentId, WebSocket socket)
    {
        if (_students.TryGetValue(studentId, out var existing) && ReferenceEquals(existing.Socket, socket))
        {
            if (_students.TryRemove(studentId, out var removed))
            {
                lock (_focusLock)
                {
                    if (string.Equals(_focusedStudentId, studentId, StringComparison.OrdinalIgnoreCase))
                        _focusedStudentId = null;
                }
                AddLog("warn", removed.DisplayName, "Bağlantı kesildi.");
                OnStudentRemoved?.Invoke(studentId);
            }
        }
    }

    public bool TryGet(string studentId, out StudentSession? session) => _students.TryGetValue(studentId, out session);

    public List<StudentSummaryDto> GetAllSummaries()
    {
        return _students.Values
            .Select(s => s.ToSummary())
            .OrderByDescending(s => s.SuspiciousCount > 0)
            .ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public List<ActivityLogEntry> GetLogs() => _logs.Reverse().ToList();

    public void AddLog(string level, string source, string message)
    {
        var entry = new ActivityLogEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            Level = level,
            Source = source,
            Message = message
        };
        _logs.Enqueue(entry);
        while (_logs.Count > 200)
            _logs.TryDequeue(out _);
        OnLogAdded?.Invoke(entry);
    }

    public void HandleFrame(StudentSession session, int width, int height, byte[] jpegBytes)
    {
        session.UpdateFrame(width, height, jpegBytes);
        OnFrameReceived?.Invoke(session.StudentId, width, height, jpegBytes);
    }

    public void HandleProcesses(StudentSession session, List<ProcessInfoDto> processes)
    {
        var prevSuspicious = session.ToSummary().SuspiciousCount;
        session.UpdateProcesses(processes);
        var summary = session.ToSummary();
        if (summary.SuspiciousCount > 0 && summary.SuspiciousCount > prevSuspicious)
        {
            AddLog("danger", session.DisplayName,
                $"Şüpheli uygulama tespit edildi: {string.Join(", ", summary.SuspiciousNames)}");
        }
        OnProcessesUpdated?.Invoke(session.StudentId, processes);
        OnStudentUpdated?.Invoke(summary);
    }

    public void NotifyStudentUpdated(StudentSession session)
    {
        OnStudentUpdated?.Invoke(session.ToSummary());
    }

    public async Task SetFocusedStudentAsync(string? studentId)
    {
        string? prevId;
        lock (_focusLock)
        {
            prevId = _focusedStudentId;
            _focusedStudentId = studentId;
        }

        if (!string.IsNullOrEmpty(prevId) && !string.Equals(prevId, studentId, StringComparison.OrdinalIgnoreCase))
        {
            if (_students.TryGetValue(prevId, out var prevSession))
            {
                prevSession.StreamMode = "grid";
                await SendJsonAsync(prevSession, MessageTypes.SetStreamMode, new StreamModePayload
                {
                    Mode = "grid",
                    MaxWidth = 480,
                    Quality = 55,
                    Fps = 1
                });
                OnStudentUpdated?.Invoke(prevSession.ToSummary());
            }
        }

        if (!string.IsNullOrEmpty(studentId) && _students.TryGetValue(studentId, out var nextSession))
        {
            nextSession.StreamMode = "focused";
            await SendJsonAsync(nextSession, MessageTypes.SetStreamMode, new StreamModePayload
            {
                Mode = "focused",
                MaxWidth = 1280,
                Quality = 72,
                Fps = 12
            });
            await SendEmptyAsync(nextSession, MessageTypes.RequestProcessList);
            OnStudentUpdated?.Invoke(nextSession.ToSummary());
        }
    }

    public async Task<bool> SendToStudentAsync<T>(string studentId, string type, T payload)
    {
        if (!_students.TryGetValue(studentId, out var session))
            return false;
        return await SendJsonAsync(session, type, payload);
    }

    public async Task<bool> SendEmptyToStudentAsync(string studentId, string type)
    {
        if (!_students.TryGetValue(studentId, out var session))
            return false;
        return await SendEmptyAsync(session, type);
    }

    public async Task<int> BroadcastAsync<T>(string type, T payload)
    {
        var tasks = _students.Values.Select(s => SendJsonAsync(s, type, payload)).ToList();
        var results = await Task.WhenAll(tasks);
        return results.Count(r => r);
    }

    public async Task<int> BroadcastEmptyAsync(string type)
    {
        var tasks = _students.Values.Select(s => SendEmptyAsync(s, type)).ToList();
        var results = await Task.WhenAll(tasks);
        return results.Count(r => r);
    }

    public static async Task<bool> SendJsonAsync<T>(StudentSession session, string type, T payload)
    {
        if (session.Socket.State != WebSocketState.Open)
            return false;

        var json = ProtocolSerializer.Serialize(type, payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        await session.SendLock.WaitAsync();
        try
        {
            if (session.Socket.State != WebSocketState.Open)
                return false;
            await session.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            session.SendLock.Release();
        }
    }

    public static async Task<bool> SendEmptyAsync(StudentSession session, string type)
    {
        if (session.Socket.State != WebSocketState.Open)
            return false;

        var json = ProtocolSerializer.SerializeEmpty(type);
        var bytes = Encoding.UTF8.GetBytes(json);
        await session.SendLock.WaitAsync();
        try
        {
            if (session.Socket.State != WebSocketState.Open)
                return false;
            await session.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            session.SendLock.Release();
        }
    }
}
