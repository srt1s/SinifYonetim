using System.Net;
using System.Net.WebSockets;
using System.Text;
using SinifYonetim.Shared;
using SinifYonetim.TeacherServer.Services;

namespace SinifYonetim.TeacherServer;

/// <summary>
/// Headless student listener server (WebSocket-only on /ws/student + UDP LAN discovery).
/// Serves no website or browser UI — all control happens inside the native desktop Teacher EXE.
/// </summary>
public static class StudentSocketServer
{
    public static WebApplication BuildApp(ConfigStore configStore, string[] args)
    {
        var cfg = configStore.GetSnapshot();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Any, cfg.Port);
        });

        builder.Services.AddSingleton(configStore);
        builder.Services.AddSingleton<StudentRegistry>();
        builder.Services.AddHostedService<LanDiscoveryService>();

        var app = builder.Build();

        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(15)
        });

        // Student agent WebSocket endpoint only
        app.Map("/ws/student", async (HttpContext ctx, StudentRegistry registry, ConfigStore store) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            var remoteIp = ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "unknown";
            await HandleStudentConnectionAsync(ws, remoteIp, registry, store, ctx.RequestAborted);
        });

        // Reject all browser / web requests cleanly (no website served)
        app.MapFallback(() => Results.StatusCode(StatusCodes.Status404NotFound));

        return app;
    }

    private static async Task HandleStudentConnectionAsync(
        WebSocket socket,
        string remoteIp,
        StudentRegistry registry,
        ConfigStore configStore,
        CancellationToken ct)
    {
        StudentSession? session = null;
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();

        try
        {
            using var helloCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            helloCts.CancelAfter(TimeSpan.FromSeconds(10));

            var (msgType, data) = await ReceiveFullMessageAsync(socket, buffer, ms, helloCts.Token);
            if (msgType != WebSocketMessageType.Text || data is null)
            {
                await SafeCloseAsync(socket, WebSocketCloseStatus.ProtocolError, "Expected hello");
                return;
            }

            var env = ProtocolSerializer.DeserializeEnvelope(Encoding.UTF8.GetString(data));
            if (env?.Type != MessageTypes.Hello)
            {
                await SafeCloseAsync(socket, WebSocketCloseStatus.ProtocolError, "Expected hello");
                return;
            }

            var hello = ProtocolSerializer.DeserializePayload<StudentHelloPayload>(env);
            var cfg = configStore.GetSnapshot();
            if (hello is null || string.IsNullOrWhiteSpace(hello.StudentId) ||
                !string.Equals(hello.RoomPin?.Trim(), cfg.RoomPin, StringComparison.Ordinal))
            {
                var errJson = ProtocolSerializer.Serialize(MessageTypes.AuthError, new AuthErrorPayload
                {
                    Message = "Sınıf PIN kodu hatalı!"
                });
                await socket.SendAsync(Encoding.UTF8.GetBytes(errJson), WebSocketMessageType.Text, true, CancellationToken.None);
                await SafeCloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "Invalid PIN");
                registry.AddLog("warn", remoteIp, $"Hatalı PIN denemesi ({hello?.MachineName ?? "Bilinmeyen PC"})");
                return;
            }

            session = registry.RegisterOrReplace(hello, remoteIp, socket);

            var welcome = new WelcomePayload
            {
                ServerName = cfg.ServerName,
                StreamMode = new StreamModePayload
                {
                    Mode = "grid",
                    MaxWidth = 480,
                    Quality = 55,
                    Fps = 1
                },
                Policy = configStore.GetPolicy(),
                LockState = new LockScreenPayload { Locked = false }
            };
            await StudentRegistry.SendJsonAsync(session, MessageTypes.Welcome, welcome);
            await StudentRegistry.SendEmptyAsync(session, MessageTypes.RequestProcessList);

            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var (type, payloadBytes) = await ReceiveFullMessageAsync(socket, buffer, ms, ct);
                if (type == WebSocketMessageType.Close || payloadBytes is null)
                    break;

                if (type == WebSocketMessageType.Binary)
                {
                    if (ProtocolSerializer.TryUnpackFrame(payloadBytes, out var w, out var h, out var jpeg))
                    {
                        registry.HandleFrame(session, w, h, jpeg);
                    }
                }
                else if (type == WebSocketMessageType.Text)
                {
                    var text = Encoding.UTF8.GetString(payloadBytes);
                    var incoming = ProtocolSerializer.DeserializeEnvelope(text);
                    if (incoming is null)
                        continue;

                    switch (incoming.Type)
                    {
                        case MessageTypes.Heartbeat:
                            session.LastSeenUtc = DateTimeOffset.UtcNow;
                            break;

                        case MessageTypes.ProcessList:
                            var procPayload = ProtocolSerializer.DeserializePayload<ProcessListPayload>(incoming);
                            if (procPayload is not null)
                                registry.HandleProcesses(session, procPayload.Processes);
                            break;

                        case MessageTypes.CommandResult:
                            var res = ProtocolSerializer.DeserializePayload<CommandResultPayload>(incoming);
                            if (res is not null)
                            {
                                registry.AddLog(res.Success ? "success" : "warn", session.DisplayName, res.Message);
                            }
                            break;

                        case MessageTypes.SuspiciousAutoKilled:
                            var autoKilled = ProtocolSerializer.DeserializePayload<SuspiciousAutoKilledPayload>(incoming);
                            if (autoKilled is not null)
                            {
                                registry.AddLog("danger", session.DisplayName,
                                    $"Otomatik engellendi: {autoKilled.ProcessName} (PID {autoKilled.Pid}) [Kural: {autoKilled.MatchedRule}]");
                            }
                            break;
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            if (session is not null)
                registry.Unregister(session.StudentId, socket);
        }
    }

    private static async Task<(WebSocketMessageType Type, byte[]? Data)> ReceiveFullMessageAsync(
        WebSocket socket,
        byte[] buffer,
        MemoryStream ms,
        CancellationToken ct)
    {
        ms.SetLength(0);
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return (WebSocketMessageType.Close, null);
            ms.Write(buffer, 0, result.Count);
            if (ms.Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("WebSocket message exceeded 10 MB limit.");
        } while (!result.EndOfMessage);

        return (result.MessageType, ms.ToArray());
    }

    private static async Task SafeCloseAsync(WebSocket socket, WebSocketCloseStatus status, string desc)
    {
        try
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await socket.CloseAsync(status, desc, CancellationToken.None);
        }
        catch { }
    }
}
