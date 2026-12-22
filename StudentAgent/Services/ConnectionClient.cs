using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using SinifYonetim.Shared;

namespace SinifYonetim.StudentAgent.Services;

public enum AgentConnectionState
{
    Disconnected,
    Discovering,
    Connecting,
    Connected,
    AuthError
}

public sealed class ConnectionClient : IDisposable
{
    private readonly AgentConfigStore _configStore;
    private readonly ScreenCaptureService _screenCapture;
    private readonly InputControlService _inputControl;
    private readonly ProcessManagerService _processManager;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private readonly object _stateLock = new();
    private StreamModePayload _streamMode = new() { Mode = "grid", MaxWidth = 480, Quality = 55, Fps = 1 };
    private PolicyPayload _policy = new()
    {
        SuspiciousKeywords = new List<string>(ProtocolConstants.DefaultSuspiciousKeywords),
        AutoKillSuspicious = false
    };

    private CancellationTokenSource? _lifecycleCts;
    private CancellationTokenSource? _reconnectCts;
    private Task? _runTask;
    private bool _disposed;

    public event Action<AgentConnectionState, string>? OnStatusChanged;
    public event Action<bool, string>? OnLockStateChanged;
    public event Action<string, string>? OnAnnouncementReceived;

    public ConnectionClient(
        AgentConfigStore configStore,
        ScreenCaptureService screenCapture,
        InputControlService inputControl,
        ProcessManagerService processManager)
    {
        _configStore = configStore;
        _screenCapture = screenCapture;
        _inputControl = inputControl;
        _processManager = processManager;
    }

    public void Start()
    {
        if (_runTask is not null)
            return;
        _lifecycleCts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunLoopAsync(_lifecycleCts.Token));
    }

    public void TriggerReconnect()
    {
        try { _reconnectCts?.Cancel(); } catch { }
    }

    public async Task StopAsync()
    {
        try { _lifecycleCts?.Cancel(); } catch { }
        try { _reconnectCts?.Cancel(); } catch { }
        if (_runTask is not null)
        {
            try { await _runTask.WaitAsync(TimeSpan.FromSeconds(4)); } catch { }
        }
    }

    private async Task RunLoopAsync(CancellationToken outerCt)
    {
        int backoffMs = 2000;

        while (!outerCt.IsCancellationRequested)
        {
            _reconnectCts?.Dispose();
            _reconnectCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
            var sessionCt = _reconnectCts.Token;

            try
            {
                var cfg = _configStore.GetSnapshot();
                string targetHost = cfg.TeacherHost;
                int targetPort = cfg.TeacherPort;

                if (string.IsNullOrWhiteSpace(targetHost) || cfg.AutoDiscover)
                {
                    SetStatus(AgentConnectionState.Discovering, "Öğretmen sunucusu ağda aranıyor...");
                    var discovered = await LanDiscoveryClient.DiscoverAsync(sessionCt, 1800);
                    if (discovered is not null)
                    {
                        targetHost = discovered.Host;
                        targetPort = discovered.Port;
                    }
                }

                if (string.IsNullOrWhiteSpace(targetHost))
                {
                    SetStatus(AgentConnectionState.Disconnected, "Öğretmen sunucusu bulunamadı. Yeniden aranıyor...");
                    await SafeDelay(3000, sessionCt);
                    continue;
                }

                var wsUri = new Uri($"ws://{targetHost}:{targetPort}/ws/student");
                SetStatus(AgentConnectionState.Connecting, $"Bağlanılıyor: {targetHost}:{targetPort}");

                using var ws = new ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);

                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(sessionCt))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                    await ws.ConnectAsync(wsUri, connectTimeout.Token);
                }

                // Send Hello handshake
                var (sw, sh) = _screenCapture.GetPrimaryScreenSize();
                var hello = new StudentHelloPayload
                {
                    StudentId = cfg.StudentId,
                    DisplayName = cfg.DisplayName,
                    MachineName = Environment.MachineName,
                    UserName = Environment.UserName,
                    OsVersion = Environment.OSVersion.VersionString,
                    ScreenWidth = sw,
                    ScreenHeight = sh,
                    AgentVersion = ProtocolConstants.AppVersion,
                    RoomPin = cfg.RoomPin
                };
                await SendTextAsync(ws, ProtocolSerializer.Serialize(MessageTypes.Hello, hello), sessionCt);

                // Wait for welcome or auth_error
                var firstMsg = await ReceiveTextMessageAsync(ws, sessionCt, TimeSpan.FromSeconds(10));
                if (firstMsg is null)
                    throw new IOException("Sunucudan yanıt alınamadı.");

                var firstEnv = ProtocolSerializer.DeserializeEnvelope(firstMsg);
                if (firstEnv?.Type == MessageTypes.AuthError)
                {
                    var err = ProtocolSerializer.DeserializePayload<AuthErrorPayload>(firstEnv);
                    SetStatus(AgentConnectionState.AuthError, err?.Message ?? "Sınıf PIN kodu hatalı!");
                    await SafeDelay(6000, sessionCt);
                    continue;
                }

                if (firstEnv?.Type != MessageTypes.Welcome)
                    throw new IOException("Beklenmeyen sunucu yanıtı.");

                var welcome = ProtocolSerializer.DeserializePayload<WelcomePayload>(firstEnv);
                if (welcome is not null)
                {
                    lock (_stateLock)
                    {
                        if (welcome.StreamMode is not null) _streamMode = welcome.StreamMode;
                        if (welcome.Policy is not null) _policy = welcome.Policy;
                    }
                    if (welcome.LockState is not null)
                        OnLockStateChanged?.Invoke(welcome.LockState.Locked, welcome.LockState.Message);
                }

                backoffMs = 2000;
                SetStatus(AgentConnectionState.Connected,
                    $"Bağlı: {welcome?.ServerName ?? targetHost} ({targetHost}:{targetPort})");

                // Start concurrent loops for this active session
                using var sessionLoopCts = CancellationTokenSource.CreateLinkedTokenSource(sessionCt);
                var receiveTask = ReceiveLoopAsync(ws, sessionLoopCts.Token);
                var screenTask = ScreenLoopAsync(ws, sessionLoopCts.Token);
                var processTask = ProcessAndHeartbeatLoopAsync(ws, sessionLoopCts.Token);

                await Task.WhenAny(receiveTask, screenTask, processTask);
                sessionLoopCts.Cancel();
                try { await Task.WhenAll(receiveTask, screenTask, processTask); } catch { }
            }
            catch (OperationCanceledException) when (outerCt.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                // Manual reconnect triggered
                backoffMs = 500;
            }
            catch (Exception ex)
            {
                SetStatus(AgentConnectionState.Disconnected, $"Bağlantı kesildi ({ex.Message}). Yeniden bağlanılıyor...");
            }
            finally
            {
                // Safety: always unlock screen if teacher disconnects
                OnLockStateChanged?.Invoke(false, string.Empty);
            }

            if (!outerCt.IsCancellationRequested)
            {
                await SafeDelay(backoffMs, _reconnectCts.Token);
                backoffMs = Math.Min(backoffMs + 1000, 6000);
            }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();

        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    return;
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text)
                continue;

            var json = Encoding.UTF8.GetString(ms.ToArray());
            var env = ProtocolSerializer.DeserializeEnvelope(json);
            if (env is null)
                continue;

            await HandleCommandAsync(ws, env, ct);
        }
    }

    private async Task HandleCommandAsync(ClientWebSocket ws, Envelope env, CancellationToken ct)
    {
        switch (env.Type)
        {
            case MessageTypes.SetStreamMode:
                var mode = ProtocolSerializer.DeserializePayload<StreamModePayload>(env);
                if (mode is not null)
                {
                    lock (_stateLock) _streamMode = mode;
                }
                break;

            case MessageTypes.UpdatePolicy:
                var pol = ProtocolSerializer.DeserializePayload<PolicyPayload>(env);
                if (pol is not null)
                {
                    lock (_stateLock) _policy = pol;
                    await SendProcessSnapshotAsync(ws, ct);
                }
                break;

            case MessageTypes.RequestProcessList:
                await SendProcessSnapshotAsync(ws, ct);
                break;

            case MessageTypes.KillProcess:
                var killReq = ProtocolSerializer.DeserializePayload<KillProcessPayload>(env);
                if (killReq is not null)
                {
                    var res = _processManager.KillProcess(killReq);
                    await SendTextAsync(ws, ProtocolSerializer.Serialize(MessageTypes.CommandResult, res), ct);
                    await SendProcessSnapshotAsync(ws, ct);
                }
                break;

            case MessageTypes.KillSuspicious:
                List<string> keywords;
                lock (_stateLock) keywords = new List<string>(_policy.SuspiciousKeywords);
                var (killAllRes, _) = _processManager.KillAllSuspicious(keywords);
                await SendTextAsync(ws, ProtocolSerializer.Serialize(MessageTypes.CommandResult, killAllRes), ct);
                await SendProcessSnapshotAsync(ws, ct);
                break;

            case MessageTypes.InputEvent:
                var input = ProtocolSerializer.DeserializePayload<InputEventPayload>(env);
                if (input is not null)
                {
                    _inputControl.HandleInput(input);
                }
                break;

            case MessageTypes.SetLockScreen:
                var lockPayload = ProtocolSerializer.DeserializePayload<LockScreenPayload>(env);
                if (lockPayload is not null)
                {
                    OnLockStateChanged?.Invoke(lockPayload.Locked, lockPayload.Message);
                }
                break;

            case MessageTypes.ShowAnnouncement:
                var ann = ProtocolSerializer.DeserializePayload<AnnouncementPayload>(env);
                if (ann is not null && !string.IsNullOrWhiteSpace(ann.Message))
                {
                    OnAnnouncementReceived?.Invoke(ann.Title, ann.Message);
                }
                break;

            case MessageTypes.OpenUrl:
                var urlPayload = ProtocolSerializer.DeserializePayload<OpenUrlPayload>(env);
                if (urlPayload is not null &&
                    Uri.TryCreate(urlPayload.Url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
                    }
                    catch { }
                }
                break;

            case MessageTypes.Ping:
                await SendTextAsync(ws, ProtocolSerializer.SerializeEmpty(MessageTypes.Heartbeat), ct);
                break;
        }
    }

    private async Task ScreenLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            StreamModePayload mode;
            lock (_stateLock)
            {
                mode = new StreamModePayload
                {
                    Mode = _streamMode.Mode,
                    MaxWidth = _streamMode.MaxWidth,
                    Quality = _streamMode.Quality,
                    Fps = _streamMode.Fps
                };
            }

            if (string.Equals(mode.Mode, "paused", StringComparison.OrdinalIgnoreCase) || mode.Fps <= 0)
            {
                await SafeDelay(500, ct);
                continue;
            }

            int intervalMs = Math.Clamp(1000 / Math.Max(1, mode.Fps), 65, 2000);
            sw.Restart();

            var frame = _screenCapture.CaptureJpeg(mode.MaxWidth, mode.Quality);
            if (frame is not null)
            {
                var packet = ProtocolSerializer.PackFrame(frame.Value.Width, frame.Value.Height, frame.Value.JpegBytes);
                await SendBinaryAsync(ws, packet, ct);
            }

            var elapsed = (int)sw.ElapsedMilliseconds;
            var remaining = intervalMs - elapsed;
            if (remaining > 10)
            {
                await SafeDelay(remaining, ct);
            }
        }
    }

    private async Task ProcessAndHeartbeatLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            await SendProcessSnapshotAsync(ws, ct);
            await SendTextAsync(ws, ProtocolSerializer.SerializeEmpty(MessageTypes.Heartbeat), ct);

            bool isFocused;
            lock (_stateLock) isFocused = string.Equals(_streamMode.Mode, "focused", StringComparison.OrdinalIgnoreCase);

            await SafeDelay(isFocused ? 2000 : 4500, ct);
        }
    }

    private async Task SendProcessSnapshotAsync(ClientWebSocket ws, CancellationToken ct)
    {
        List<string> keywords;
        bool autoKill;
        lock (_stateLock)
        {
            keywords = new List<string>(_policy.SuspiciousKeywords);
            autoKill = _policy.AutoKillSuspicious;
        }

        if (autoKill && keywords.Count > 0)
        {
            var (_, killedItems) = _processManager.KillAllSuspicious(keywords);
            foreach (var item in killedItems)
            {
                await SendTextAsync(ws, ProtocolSerializer.Serialize(MessageTypes.SuspiciousAutoKilled, item), ct);
            }
        }

        var procs = _processManager.CollectProcesses(keywords);
        var payload = new ProcessListPayload
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            Processes = procs
        };
        await SendTextAsync(ws, ProtocolSerializer.Serialize(MessageTypes.ProcessList, payload), ct);
    }

    private async Task SendTextAsync(ClientWebSocket ws, string text, CancellationToken ct)
    {
        if (ws.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(text);
        await _sendLock.WaitAsync(ct);
        try
        {
            if (ws.State != WebSocketState.Open) return;
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task SendBinaryAsync(ClientWebSocket ws, byte[] packet, CancellationToken ct)
    {
        if (ws.State != WebSocketState.Open) return;
        await _sendLock.WaitAsync(ct);
        try
        {
            if (ws.State != WebSocketState.Open) return;
            await ws.SendAsync(packet, WebSocketMessageType.Binary, true, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private static async Task<string?> ReceiveTextMessageAsync(ClientWebSocket ws, CancellationToken ct, TimeSpan timeout)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await ws.ReceiveAsync(buffer, cts.Token);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return result.MessageType == WebSocketMessageType.Text
            ? Encoding.UTF8.GetString(ms.ToArray())
            : null;
    }

    private void SetStatus(AgentConnectionState state, string detail)
    {
        OnStatusChanged?.Invoke(state, detail);
    }

    private static async Task SafeDelay(int ms, CancellationToken ct)
    {
        try { await Task.Delay(ms, ct); } catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifecycleCts?.Cancel();
        _reconnectCts?.Cancel();
        _lifecycleCts?.Dispose();
        _reconnectCts?.Dispose();
        _sendLock.Dispose();
    }
}
