using System.Windows.Forms;
using SinifYonetim.TeacherServer;
using SinifYonetim.TeacherServer.Services;
using SinifYonetim.TeacherServer.UI;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var headless = args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase));
        int? portOverride = ParseIntArg(args, "--port");
        string? pinOverride = ParseStringArg(args, "--pin");
        string? configOverride = ParseStringArg(args, "--config");

        var configStore = new ConfigStore(configOverride, portOverride, pinOverride);
        var app = StudentSocketServer.BuildApp(configStore, args);

        if (headless)
        {
            Console.WriteLine($"[SinifYonetim] OgretmenPaneli headless modda baslatiliyor (Port: {configStore.GetSnapshot().Port})");
            app.Run();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var singleInstance = new Mutex(true, "Global\\SinifYonetim_TeacherServer_Mutex", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Öğretmen Paneli zaten çalışıyor. Sağ alt sistem tepsisinden pencereyi açabilirsiniz.",
                "Sınıf Yönetimi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            app.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Sunucu {configStore.GetSnapshot().Port} portunda başlatılamadı.\nDetay: {ex.Message}",
                "Başlatma Hatası",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var registry = app.Services.GetRequiredService<StudentRegistry>();
        var mainForm = new TeacherMainForm(configStore, registry, () =>
        {
            try { app.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); } catch { }
        });

        Application.Run(mainForm);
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
