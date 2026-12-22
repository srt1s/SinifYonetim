using System.Windows.Forms;
using SinifYonetim.StudentAgent;
using SinifYonetim.StudentAgent.Services;
using SinifYonetim.StudentAgent.UI;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var headless = args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase));
        var dryRunInput = args.Any(a => a.Equals("--dry-run-input", StringComparison.OrdinalIgnoreCase));
        var allowMultiple = args.Any(a => a.Equals("--allow-multiple", StringComparison.OrdinalIgnoreCase));

        string? host = ParseStringArg(args, "--host");
        int? port = ParseIntArg(args, "--port");
        string? pin = ParseStringArg(args, "--pin");
        string? name = ParseStringArg(args, "--name");
        string? id = ParseStringArg(args, "--id");
        string? configPath = ParseStringArg(args, "--config");

        var configStore = new AgentConfigStore(configPath, host, port, pin, name, id);
        var screenCapture = new ScreenCaptureService();
        var inputControl = new InputControlService(dryRun: dryRunInput);
        var processManager = new ProcessManagerService();
        var client = new ConnectionClient(configStore, screenCapture, inputControl, processManager);

        if (headless)
        {
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            client.OnStatusChanged += (st, msg) => Console.WriteLine($"[StudentAgent] {st}: {msg}");
            client.Start();
            try
            {
                Task.Delay(Timeout.Infinite, cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { }
            client.StopAsync().GetAwaiter().GetResult();
            client.Dispose();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Mutex? singleInstance = null;
        if (!allowMultiple)
        {
            singleInstance = new Mutex(true, "Global\\SinifYonetim_StudentAgent_Mutex", out var createdNew);
            if (!createdNew)
            {
                singleInstance.Dispose();
                return;
            }
        }

        try
        {
            var ctx = new TrayApplicationContext(configStore, client);
            Application.Run(ctx);
        }
        finally
        {
            singleInstance?.Dispose();
        }
    }

    private static int? ParseIntArg(string[] args, string name)
    {
        var val = ParseStringArg(args, name);
        return int.TryParse(val, out var n) ? n : null;
    }

    private static string? ParseStringArg(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
