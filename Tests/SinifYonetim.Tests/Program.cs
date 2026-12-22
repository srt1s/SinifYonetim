using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SinifYonetim.Shared;
using SinifYonetim.StudentAgent;
using SinifYonetim.StudentAgent.Services;
using SinifYonetim.TeacherServer;
using SinifYonetim.TeacherServer.Services;

int passed = 0;
int failed = 0;

async Task RunTest(string name, Func<Task> body)
{
    try
    {
        await body();
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
    }
}

void Assert(bool cond, string message)
{
    if (!cond) throw new Exception(message);
}

Console.WriteLine("=== SinifYonetim (Pure Desktop EXE) Otomatik Test Paketi ===");

// 1. Protocol & Binary Frame Unit Tests
await RunTest("Protocol JSON roundtrip & binary frame pack/unpack", () =>
{
    var hello = new StudentHelloPayload
    {
        StudentId = "stu-1",
        DisplayName = "Masa-01",
        MachineName = "PC01",
        RoomPin = "4321",
        ScreenWidth = 1920,
        ScreenHeight = 1080
    };
    var json = ProtocolSerializer.Serialize(MessageTypes.Hello, hello);
    var env = ProtocolSerializer.DeserializeEnvelope(json);
    Assert(env is not null && env.Type == MessageTypes.Hello, "Envelope mismatch");
    var decoded = ProtocolSerializer.DeserializePayload<StudentHelloPayload>(env!);
    Assert(decoded?.StudentId == "stu-1" && decoded.RoomPin == "4321", "Payload mismatch");

    var sampleJpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0xFF, 0xD9 };
    var packed = ProtocolSerializer.PackFrame(640, 360, sampleJpeg);
    Assert(ProtocolSerializer.TryUnpackFrame(packed, out var w, out var h, out var unpacked), "Unpack failed");
    Assert(w == 640 && h == 360 && unpacked.SequenceEqual(sampleJpeg), "Frame contents mismatch");
    Assert(!ProtocolSerializer.TryUnpackFrame(new byte[] { 9, 0, 0 }, out _, out _, out _), "Invalid frame should fail");
    return Task.CompletedTask;
});

// 2. Suspicious keyword matching & protected process guardrails
await RunTest("Suspicious matching & protected system process guardrails", () =>
{
    var rules = new[] { "steam", "discord", "cheatengine", "youtube" };
    Assert(ProtocolSerializer.MatchSuspiciousRule("SteamWebHelper", "", rules) == "steam", "Process name should match");
    Assert(ProtocolSerializer.MatchSuspiciousRule("chrome", "Oyun Videosu - YouTube - Google Chrome", rules) == "youtube", "Window title should match");
    Assert(ProtocolSerializer.MatchSuspiciousRule("notepad", "Ders Notları", rules) is null, "Safe app should not match");

    Assert(ProtocolSerializer.IsProtectedProcess("csrss"), "csrss must be protected");
    Assert(ProtocolSerializer.IsProtectedProcess("svchost.exe"), "svchost.exe must be protected");
    Assert(ProtocolSerializer.IsProtectedProcess("OgrenciIstemci"), "OgrenciIstemci must be protected");
    Assert(!ProtocolSerializer.IsProtectedProcess("notepad"), "notepad must not be protected");
    Assert(!ProtocolSerializer.IsProtectedProcess("steam"), "steam must not be protected");
    return Task.CompletedTask;
});

// 3. Input mapping unit tests
await RunTest("InputControlService VK mapping & dry-run dispatch", () =>
{
    Assert(InputControlService.TryMapCodeToVk("KeyA", "a", out var vkA, out _) && vkA == 'A', "KeyA failed");
    Assert(InputControlService.TryMapCodeToVk("Digit7", "7", out var vk7, out _) && vk7 == '7', "Digit7 failed");
    Assert(InputControlService.TryMapCodeToVk("F4", "F4", out var vkF4, out _) && vkF4 == 0x73, "F4 failed");
    Assert(InputControlService.TryMapCodeToVk("ArrowUp", "ArrowUp", out var vkUp, out var ext) && vkUp == 0x26 && ext, "ArrowUp failed");

    var inputSvc = new InputControlService(dryRun: true);
    inputSvc.HandleInput(new InputEventPayload { Kind = "mouse_move", X = 0.5, Y = 0.5 });
    inputSvc.HandleInput(new InputEventPayload { Kind = "text_input", Text = "Merhaba şğıöçÜ" });
    Assert(inputSvc.ProcessedEventsCount == 2, "Expected 2 processed input events");
    return Task.CompletedTask;
});

// 4. Screen capture unit test
await RunTest("ScreenCaptureService produces valid scaled JPEG", () =>
{
    var cap = new ScreenCaptureService();
    var frame = cap.CaptureJpeg(480, 60);
    Assert(frame is not null, "Screen capture returned null");
    Assert(frame!.Value.Width <= 480 && frame.Value.Height > 0, $"Unexpected dimensions {frame.Value.Width}x{frame.Value.Height}");
    Assert(frame.Value.JpegBytes.Length > 100 && frame.Value.JpegBytes[0] == 0xFF && frame.Value.JpegBytes[1] == 0xD8, "Invalid JPEG header");
    return Task.CompletedTask;
});

// 5. ProcessManagerService protection & real kill test
await RunTest("ProcessManagerService protects self & kills disposable process", async () =>
{
    var pm = new ProcessManagerService();
    var selfKill = pm.KillProcess(new KillProcessPayload { Pid = Environment.ProcessId });
    Assert(!selfKill.Success, "Self kill must be blocked");

    var svchostKill = pm.KillProcess(new KillProcessPayload { ProcessName = "svchost" });
    Assert(!svchostKill.Success, "Protected process kill must be blocked");

    using var dummy = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1")
    {
        CreateNoWindow = true,
        UseShellExecute = false
    })!;

    try
    {
        await Task.Delay(250);
        var list = pm.CollectProcesses(new[] { "ping" });
        var found = list.FirstOrDefault(p => p.Pid == dummy.Id);
        Assert(found is not null, "Disposable ping process not found in list");
        Assert(found!.IsSuspicious && found.MatchedRule == "ping", "Disposable process not flagged suspicious");

        var res = pm.KillProcess(new KillProcessPayload { Pid = dummy.Id });
        Assert(res.Success && res.AffectedCount == 1, $"Expected kill success, got: {res.Message}");
        Assert(dummy.WaitForExit(3000), "Disposable process did not exit after kill");
    }
    finally
    {
        try { if (!dummy.HasExited) dummy.Kill(); } catch { }
    }
});

// 6. Full End-to-End Integration Test (Pure Desktop TeacherServer + StudentAgent)
var testPort = 18086;
var testPin = "LAB99";
var tempDir = Path.Combine(Path.GetTempPath(), "SinifYonetimTest_" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tempDir);
var teacherCfgPath = Path.Combine(tempDir, "teacher.json");
var studentCfgPath = Path.Combine(tempDir, "student.json");

var teacherConfigStore = new ConfigStore(teacherCfgPath, portOverride: testPort, pinOverride: testPin);
var app = StudentSocketServer.BuildApp(teacherConfigStore, Array.Empty<string>());
await app.StartAsync();

var registry = app.Services.GetRequiredService<StudentRegistry>();
using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{testPort}") };

try
{
    await RunTest("E2E: No website is served (HTTP / returns 404)", async () =>
    {
        var resp = await http.GetAsync("/");
        Assert(resp.StatusCode == HttpStatusCode.NotFound, $"Expected 404 (no website), got {resp.StatusCode}");
    });

    await RunTest("E2E: Invalid PIN is rejected with auth_error", async () =>
    {
        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{testPort}/ws/student"), CancellationToken.None);
        var badHello = ProtocolSerializer.Serialize(MessageTypes.Hello, new StudentHelloPayload
        {
            StudentId = "bad-stu",
            DisplayName = "Hacker",
            MachineName = "BADPC",
            RoomPin = "WRONG_PIN"
        });
        await ws.SendAsync(Encoding.UTF8.GetBytes(badHello), WebSocketMessageType.Text, true, CancellationToken.None);

        var buf = new byte[4096];
        var res = await ws.ReceiveAsync(buf, CancellationToken.None);
        var text = Encoding.UTF8.GetString(buf, 0, res.Count);
        var env = ProtocolSerializer.DeserializeEnvelope(text);
        Assert(env?.Type == MessageTypes.AuthError, $"Expected auth_error, got {env?.Type}");
        Assert(registry.Count == 0, "Invalid student should not be registered");
    });

    // Launch real StudentAgent ConnectionClient
    var studentCfgStore = new AgentConfigStore(
        customConfigPath: studentCfgPath,
        hostOverride: "127.0.0.1",
        portOverride: testPort,
        pinOverride: testPin,
        nameOverride: "Ogrenci-Masa-07",
        studentIdOverride: "e2e-student-07");

    var inputService = new InputControlService(dryRun: true);
    var agentClient = new ConnectionClient(
        studentCfgStore,
        new ScreenCaptureService(),
        inputService,
        new ProcessManagerService());

    bool lockReceived = false;
    string? announcementReceived = null;
    agentClient.OnLockStateChanged += (locked, _) => { if (locked) lockReceived = true; };
    agentClient.OnAnnouncementReceived += (_, msg) => { announcementReceived = msg; };

    agentClient.Start();

    try
    {
        await RunTest("E2E: StudentAgent connects, streams JPEG frames & reports processes to TeacherRegistry", async () =>
        {
            StudentSession? session = null;
            for (int i = 0; i < 40; i++)
            {
                if (registry.TryGet("e2e-student-07", out session) && session is not null)
                {
                    var s = session.ToSummary();
                    if (s.HasFrame && s.ProcessCount > 0)
                        break;
                }
                await Task.Delay(250);
            }
            Assert(session is not null, "Student did not connect");
            var summary = session!.ToSummary();
            Assert(summary.DisplayName == "Ogrenci-Masa-07", "Display name mismatch");
            Assert(summary.HasFrame, "Student did not send JPEG screen frame");
            Assert(summary.ProcessCount > 0, "Student did not report processes");

            var (jpeg, w, h) = session.GetLatestFrame();
            Assert(jpeg is { Length: > 100 } && jpeg[0] == 0xFF && jpeg[1] == 0xD8 && w > 0 && h > 0, "Invalid JPEG frame in registry");
        });

        await RunTest("E2E: Native focus mode & direct remote input relay to StudentAgent", async () =>
        {
            await registry.SetFocusedStudentAsync("e2e-student-07");
            await registry.SendToStudentAsync("e2e-student-07", MessageTypes.InputEvent, new InputEventPayload
            {
                Kind = "mouse_move",
                X = 0.42,
                Y = 0.73
            });
            await registry.SendToStudentAsync("e2e-student-07", MessageTypes.InputEvent, new InputEventPayload
            {
                Kind = "text_input",
                Text = "Merhaba Öğrenci"
            });

            for (int i = 0; i < 20 && inputService.ProcessedEventsCount < 2; i++)
                await Task.Delay(150);

            Assert(inputService.ProcessedEventsCount >= 2, $"Expected >=2 remote inputs, got {inputService.ProcessedEventsCount}");
            await registry.SetFocusedStudentAsync(null);
        });

        await RunTest("E2E: Suspicious process detection & remote kill via TeacherRegistry", async () =>
        {
            using var dummy = Process.Start(new ProcessStartInfo("ping.exe", "-n 40 127.0.0.1")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })!;

            try
            {
                teacherConfigStore.UpdatePolicy(new[] { "ping", "steam" }, autoKill: false);
                await registry.BroadcastAsync(MessageTypes.UpdatePolicy, teacherConfigStore.GetPolicy());

                bool detected = false;
                for (int i = 0; i < 30; i++)
                {
                    if (registry.TryGet("e2e-student-07", out var sess) && sess is not null)
                    {
                        if (sess.GetProcesses().Any(p => p.Pid == dummy.Id && p.IsSuspicious))
                        {
                            detected = true;
                            break;
                        }
                    }
                    await Task.Delay(250);
                }
                Assert(detected, "Teacher did not receive suspicious flag for disposable process");

                await registry.SendEmptyToStudentAsync("e2e-student-07", MessageTypes.KillSuspicious);
                Assert(dummy.WaitForExit(5000), "StudentAgent did not terminate suspicious process");
            }
            finally
            {
                try { if (!dummy.HasExited) dummy.Kill(); } catch { }
            }
        });

        await RunTest("E2E: Screen lock & announcement commands reach StudentAgent", async () =>
        {
            await registry.SendToStudentAsync("e2e-student-07", MessageTypes.SetLockScreen, new LockScreenPayload
            {
                Locked = true,
                Message = "Tahtaya bakınız"
            });
            await registry.SendToStudentAsync("e2e-student-07", MessageTypes.ShowAnnouncement, new AnnouncementPayload
            {
                Title = "Test",
                Message = "Sınav başladı!"
            });

            for (int i = 0; i < 20 && (!lockReceived || announcementReceived is null); i++)
                await Task.Delay(150);

            Assert(lockReceived, "Lock state was not received by StudentAgent");
            Assert(announcementReceived == "Sınav başladı!", $"Announcement mismatch: {announcementReceived}");

            await registry.SendToStudentAsync("e2e-student-07", MessageTypes.SetLockScreen, new LockScreenPayload { Locked = false });
        });

        await RunTest("E2E: AutoKillSuspicious (Exam Mode) automatically terminates newly launched suspicious app", async () =>
        {
            teacherConfigStore.UpdatePolicy(new[] { "ping" }, autoKill: true);
            await registry.BroadcastAsync(MessageTypes.UpdatePolicy, teacherConfigStore.GetPolicy());
            await Task.Delay(300);

            using var dummy = Process.Start(new ProcessStartInfo("ping.exe", "-n 40 127.0.0.1")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })!;

            try
            {
                await registry.SendEmptyToStudentAsync("e2e-student-07", MessageTypes.RequestProcessList);
                Assert(dummy.WaitForExit(6000), "AutoKillSuspicious did not automatically terminate suspicious process");

                bool logged = false;
                for (int i = 0; i < 25; i++)
                {
                    if (registry.GetLogs().Any(l => l.Message.Contains("Otomatik engellendi")))
                    {
                        logged = true;
                        break;
                    }
                    await Task.Delay(100);
                }
                Assert(logged, "Activity log missing auto-kill entry");
            }
            finally
            {
                try { if (!dummy.HasExited) dummy.Kill(); } catch { }
                teacherConfigStore.UpdatePolicy(new[] { "steam", "discord" }, autoKill: false);
                await registry.BroadcastAsync(MessageTypes.UpdatePolicy, teacherConfigStore.GetPolicy());
            }
        });

        await RunTest("E2E: LAN UDP auto-discovery finds TeacherServer", async () =>
        {
            var discovered = await LanDiscoveryClient.DiscoverAsync(CancellationToken.None, 2500);
            Assert(discovered is not null, "UDP discovery returned null");
            Assert(discovered!.Port > 0 && discovered.Port <= 65535, $"Discovered invalid port {discovered.Port}");
        });
    }
    finally
    {
        await agentClient.StopAsync();
        agentClient.Dispose();
    }
}
finally
{
    await app.StopAsync();
    try { Directory.Delete(tempDir, recursive: true); } catch { }
}

Console.WriteLine($"=== Sonuc: {passed} basarili, {failed} basarisiz ===");
return failed == 0 ? 0 : 1;
