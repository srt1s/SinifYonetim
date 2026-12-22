using System.Drawing;
using System.Windows.Forms;
using SinifYonetim.StudentAgent.Services;

namespace SinifYonetim.StudentAgent.UI;

public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AgentConfigStore _configStore;
    private readonly ConnectionClient _client;
    private readonly NotifyIcon _trayIcon;
    private readonly Control _invoker;
    private readonly ToolStripMenuItem _statusMenuItem;

    private ScreenLockForm? _lockForm;
    private string _lastStatusText = "Başlatılıyor...";

    public TrayApplicationContext(AgentConfigStore configStore, ConnectionClient client)
    {
        _configStore = configStore;
        _client = client;

        // Hidden control on UI thread for thread-safe BeginInvoke
        _invoker = new Control();
        _invoker.CreateControl();

        _statusMenuItem = new ToolStripMenuItem("Durum: Başlatılıyor...") { Enabled = false };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Bağlantı Ayarları...", null, (_, _) => OpenSettings());
        menu.Items.Add("Yeniden Bağlan", null, (_, _) => _client.TriggerReconnect());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, async (_, _) => await ExitAsync());

        _trayIcon = new NotifyIcon
        {
            Icon = CreateStatusIcon(Color.FromArgb(245, 158, 11)),
            Text = "Sınıf Yönetimi (Öğrenci) — Bağlanıyor",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => OpenSettings();

        _client.OnStatusChanged += HandleStatusChanged;
        _client.OnLockStateChanged += HandleLockStateChanged;
        _client.OnAnnouncementReceived += HandleAnnouncementReceived;

        _client.Start();
    }

    private void RunOnUi(Action action)
    {
        if (_invoker.IsDisposed) return;
        if (_invoker.InvokeRequired)
            _invoker.BeginInvoke(action);
        else
            action();
    }

    private void HandleStatusChanged(AgentConnectionState state, string detail)
    {
        RunOnUi(() =>
        {
            _lastStatusText = detail;
            _statusMenuItem.Text = detail.Length > 55 ? detail[..55] + "..." : detail;

            var color = state switch
            {
                AgentConnectionState.Connected => Color.FromArgb(34, 197, 94),
                AgentConnectionState.AuthError => Color.FromArgb(239, 68, 68),
                AgentConnectionState.Connecting or AgentConnectionState.Discovering => Color.FromArgb(245, 158, 11),
                _ => Color.FromArgb(148, 163, 184)
            };

            var oldIcon = _trayIcon.Icon;
            _trayIcon.Icon = CreateStatusIcon(color);
            oldIcon?.Dispose();

            var shortTip = $"Sınıf Yönetimi: {detail}";
            _trayIcon.Text = shortTip.Length > 63 ? shortTip[..63] : shortTip;

            if (state == AgentConnectionState.AuthError)
            {
                _trayIcon.ShowBalloonTip(4000, "Bağlantı Hatası",
                    "Sınıf PIN kodu hatalı. Ayarlar penceresinden doğru PIN kodunu girin.",
                    ToolTipIcon.Warning);
            }
        });
    }

    private void HandleLockStateChanged(bool locked, string message)
    {
        RunOnUi(() =>
        {
            if (locked)
            {
                _lockForm ??= new ScreenLockForm();
                _lockForm.UpdateMessage(message);
                if (!_lockForm.Visible)
                    _lockForm.Show();
                _lockForm.BringToFront();
            }
            else
            {
                if (_lockForm is not null && _lockForm.Visible)
                    _lockForm.Hide();
            }
        });
    }

    private void HandleAnnouncementReceived(string title, string message)
    {
        RunOnUi(() =>
        {
            var form = new AnnouncementForm(title, message);
            form.Show();
            form.Activate();
        });
    }

    private void OpenSettings()
    {
        using var form = new SettingsForm(_configStore, _lastStatusText);
        if (form.ShowDialog() == DialogResult.OK)
        {
            _client.TriggerReconnect();
        }
    }

    private async Task ExitAsync()
    {
        _trayIcon.Visible = false;
        if (_lockForm is not null)
        {
            _lockForm.Hide();
            _lockForm.Dispose();
            _lockForm = null;
        }
        await _client.StopAsync();
        _client.Dispose();
        _trayIcon.Dispose();
        _invoker.Dispose();
        ExitThread();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern bool DestroyIcon(nint handle);

    private static Icon CreateStatusIcon(Color dotColor)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var bg = new SolidBrush(Color.FromArgb(30, 41, 59));
        g.FillEllipse(bg, 2, 2, 28, 28);
        using var pen = new Pen(Color.FromArgb(148, 163, 184), 2f);
        g.DrawEllipse(pen, 2, 2, 28, 28);
        using var dot = new SolidBrush(dotColor);
        g.FillEllipse(dot, 9, 9, 14, 14);
        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
