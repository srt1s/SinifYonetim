using System.Diagnostics;
using SinifYonetim.Shared;

namespace SinifYonetim.StudentAgent.Services;

public sealed class ProcessManagerService
{
    private readonly int _selfPid = Environment.ProcessId;

    public List<ProcessInfoDto> CollectProcesses(IEnumerable<string> suspiciousKeywords)
    {
        var keywords = suspiciousKeywords.ToList();
        var list = new List<ProcessInfoDto>();
        Process[] procs;
        try
        {
            procs = Process.GetProcesses();
        }
        catch
        {
            return list;
        }

        foreach (var p in procs)
        {
            try
            {
                var name = p.ProcessName;
                var pid = p.Id;
                var title = string.Empty;
                var hasWindow = false;
                try
                {
                    title = p.MainWindowTitle ?? string.Empty;
                    hasWindow = p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(title);
                }
                catch { }

                double memMb = 0;
                try { memMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1); } catch { }

                string exePath = string.Empty;
                try { exePath = p.MainModule?.FileName ?? string.Empty; } catch { }

                var isProtected = pid == _selfPid || pid <= 4 || ProtocolSerializer.IsProtectedProcess(name);
                var matchedRule = isProtected
                    ? null
                    : ProtocolSerializer.MatchSuspiciousRule(name, title, keywords);

                list.Add(new ProcessInfoDto
                {
                    Pid = pid,
                    Name = name,
                    WindowTitle = title,
                    MemoryMb = memMb,
                    HasWindow = hasWindow,
                    ExecutablePath = exePath,
                    IsProtected = isProtected,
                    IsSuspicious = !string.IsNullOrEmpty(matchedRule),
                    MatchedRule = matchedRule
                });
            }
            catch
            {
                // Process may have exited during enumeration
            }
            finally
            {
                p.Dispose();
            }
        }

        return list;
    }

    public CommandResultPayload KillProcess(KillProcessPayload req)
    {
        if (req.Pid is > 0)
        {
            return KillByPid(req.Pid.Value, req.KillTree);
        }

        if (!string.IsNullOrWhiteSpace(req.ProcessName))
        {
            return KillByName(req.ProcessName.Trim(), req.KillTree);
        }

        return new CommandResultPayload
        {
            Command = MessageTypes.KillProcess,
            Success = false,
            Message = "Geçersiz işlem kapatma isteği (PID veya işlem adı eksik)."
        };
    }

    private CommandResultPayload KillByPid(int pid, bool killTree)
    {
        if (pid == _selfPid || pid <= 4)
        {
            return new CommandResultPayload
            {
                Command = MessageTypes.KillProcess,
                Success = false,
                Message = $"PID {pid} korumalı sistem işlemidir, kapatılamaz."
            };
        }

        try
        {
            using var proc = Process.GetProcessById(pid);
            var name = proc.ProcessName;
            if (ProtocolSerializer.IsProtectedProcess(name))
            {
                return new CommandResultPayload
                {
                    Command = MessageTypes.KillProcess,
                    Success = false,
                    Message = $"{name} korumalı sistem işlemidir, kapatılamaz."
                };
            }

            try
            {
                proc.Kill(entireProcessTree: killTree);
            }
            catch
            {
                proc.Kill();
            }

            return new CommandResultPayload
            {
                Command = MessageTypes.KillProcess,
                Success = true,
                AffectedCount = 1,
                Message = $"{name} (PID {pid}) başarıyla kapatıldı."
            };
        }
        catch (ArgumentException)
        {
            return new CommandResultPayload
            {
                Command = MessageTypes.KillProcess,
                Success = true,
                AffectedCount = 0,
                Message = $"PID {pid} zaten kapanmış."
            };
        }
        catch (Exception ex)
        {
            return new CommandResultPayload
            {
                Command = MessageTypes.KillProcess,
                Success = false,
                Message = $"PID {pid} kapatılamadı: {ex.Message}"
            };
        }
    }

    private CommandResultPayload KillByName(string processName, bool killTree)
    {
        var clean = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;

        if (ProtocolSerializer.IsProtectedProcess(clean))
        {
            return new CommandResultPayload
            {
                Command = MessageTypes.KillProcess,
                Success = false,
                Message = $"{clean} korumalı sistem işlemidir, kapatılamaz."
            };
        }

        int killed = 0;
        foreach (var proc in Process.GetProcessesByName(clean))
        {
            try
            {
                if (proc.Id == _selfPid)
                    continue;
                try { proc.Kill(entireProcessTree: killTree); }
                catch { proc.Kill(); }
                killed++;
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        return new CommandResultPayload
        {
            Command = MessageTypes.KillProcess,
            Success = killed > 0,
            AffectedCount = killed,
            Message = killed > 0
                ? $"{clean} ({killed} işlem) kapatıldı."
                : $"{clean} adlı çalışan işlem bulunamadı veya yetki yetersiz."
        };
    }

    public (CommandResultPayload Result, List<SuspiciousAutoKilledPayload> KilledItems) KillAllSuspicious(IEnumerable<string> keywords)
    {
        var list = CollectProcesses(keywords);
        var targets = list.Where(p => p.IsSuspicious && !p.IsProtected).ToList();
        var killedItems = new List<SuspiciousAutoKilledPayload>();

        foreach (var t in targets)
        {
            var r = KillByPid(t.Pid, killTree: true);
            if (r.Success && r.AffectedCount > 0)
            {
                killedItems.Add(new SuspiciousAutoKilledPayload
                {
                    Pid = t.Pid,
                    ProcessName = t.Name,
                    MatchedRule = t.MatchedRule ?? string.Empty
                });
            }
        }

        var result = new CommandResultPayload
        {
            Command = MessageTypes.KillSuspicious,
            Success = true,
            AffectedCount = killedItems.Count,
            Message = killedItems.Count > 0
                ? $"{killedItems.Count} şüpheli işlem kapatıldı: {string.Join(", ", killedItems.Select(k => k.ProcessName).Distinct())}"
                : "Kapatılacak şüpheli işlem bulunamadı."
        };

        return (result, killedItems);
    }
}
