using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SinifYonetim.Shared;
using SinifYonetim.TeacherServer.Services;

namespace SinifYonetim.TeacherServer.UI;

public sealed class TeacherMainForm : Form
{
    private readonly ConfigStore _configStore;
    private readonly StudentRegistry _registry;
    private readonly Action _onExitRequested;
    private readonly NotifyIcon _trayIcon;

    private readonly Label _lblLanIp;
    private readonly Label _lblPin;
    private readonly Label _lblOnlineCount;
    private readonly Label _lblSuspiciousCount;

    private readonly TextBox _txtSearch;
    private readonly ComboBox _cmbFilter;
    private readonly ComboBox _cmbCardSize;

    private readonly SplitContainer _mainSplit;
    private readonly FlowLayoutPanel _gridPanel;
    private readonly Label _lblEmptyState;
    private readonly ListView _logListView;

    private readonly Dictionary<string, StudentCardControl> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StudentSummaryDto> _summaries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StudentInspectForm> _openInspectors = new(StringComparer.OrdinalIgnoreCase);

    private bool _allowExit;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(nint handle);

    public TeacherMainForm(ConfigStore configStore, StudentRegistry registry, Action onExitRequested)
    {
        _configStore = configStore;
        _registry = registry;
        _onExitRequested = onExitRequested;

        Text = "Bilişim Sınıfı Yönetim Paneli — Öğretmen";
        Size = new Size(1340, 820);
        MinimumSize = new Size(980, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        Icon = CreateServerIcon();

        // 1. Top Header Bar
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Theme.Surface,
            Padding = new Padding(16, 10, 16, 10)
        };

        var titlePanel = new Panel { Dock = DockStyle.Left, Width = 470 };
        var lblTitle = new Label
        {
            Text = "🖥  Bilişim Sınıfı Yönetim Paneli",
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = Theme.Primary,
            Location = new Point(0, 0),
            AutoSize = true
        };

        _lblLanIp = new Label
        {
            Location = new Point(2, 30),
            AutoSize = true,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface2,
            Padding = new Padding(6, 2, 6, 2),
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.8f)
        };
        _lblLanIp.Click += (_, _) => CopyLanAddress();

        _lblPin = new Label
        {
            Location = new Point(250, 30),
            AutoSize = true,
            ForeColor = Theme.PinYellow,
            BackColor = Theme.Surface2,
            Padding = new Padding(6, 2, 6, 2),
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
        };
        _lblPin.Click += (_, _) =>
        {
            var pin = _configStore.GetSnapshot().RoomPin;
            Clipboard.SetText(pin);
            _trayIcon?.ShowBalloonTip(1800, "Kopyalandı", $"Sınıf PIN kodu kopyalandı: {pin}", ToolTipIcon.Info);
        };

        titlePanel.Controls.AddRange(new Control[] { lblTitle, _lblLanIp, _lblPin });

        var actionsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 10, 0, 0)
        };

        var btnKillAll = Theme.MakeButton("⚡ Tüm Şüphelileri Kapat", Theme.Danger, 0, 34);
        btnKillAll.Click += async (_, _) => await BroadcastKillSuspiciousAsync();

        var btnLockAll = Theme.MakeButton("🔒 Tümünü Kilitle", Theme.Warn, 0, 34);
        btnLockAll.Click += async (_, _) => await BroadcastLockAsync(true);

        var btnUnlockAll = Theme.MakeButton("🔓 Kilitleri Aç", Theme.Surface2, 0, 34);
        btnUnlockAll.Click += async (_, _) => await BroadcastLockAsync(false);

        var btnAnnounceAll = Theme.MakeButton("📢 Duyuru", Theme.Primary, 0, 34);
        btnAnnounceAll.Click += async (_, _) => await BroadcastAnnounceAsync();

        var btnUrlAll = Theme.MakeButton("🌐 Site Aç", Theme.Surface2, 0, 34);
        btnUrlAll.Click += async (_, _) => await BroadcastOpenUrlAsync();

        var btnSettings = Theme.MakeButton("⚙ Ayarlar", Theme.Surface2, 0, 34);
        btnSettings.Click += async (_, _) => await OpenSettingsAsync();

        actionsFlow.Controls.AddRange(new Control[]
        {
            btnKillAll, btnLockAll, btnUnlockAll, btnAnnounceAll, btnUrlAll, btnSettings
        });

        topBar.Controls.Add(actionsFlow);
        topBar.Controls.Add(titlePanel);

        // 2. Filter & Stats Bar
        var filterBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Theme.Surface2,
            Padding = new Padding(16, 8, 16, 8)
        };

        var leftFilter = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        _txtSearch = Theme.MakeTextBox("Öğrenci, PC adı veya IP ara...", 230);
        _txtSearch.Margin = new Padding(0, 2, 10, 0);
        _txtSearch.TextChanged += (_, _) => RebuildVisibleGrid();

        _cmbFilter = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 155,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 2, 10, 0)
        };
        _cmbFilter.Items.AddRange(new object[] { "Tümü", "Sadece Şüpheliler", "Sadece Kilitliler" });
        _cmbFilter.SelectedIndex = 0;
        _cmbFilter.SelectedIndexChanged += (_, _) => RebuildVisibleGrid();

        _cmbCardSize = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 115,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 2, 10, 0)
        };
        _cmbCardSize.Items.AddRange(new object[] { "Küçük Kart", "Orta Kart", "Büyük Kart" });
        _cmbCardSize.SelectedIndex = 1;
        _cmbCardSize.SelectedIndexChanged += (_, _) => ApplyCardSizes();

        leftFilter.Controls.AddRange(new Control[] { _txtSearch, _cmbFilter, _cmbCardSize });

        var rightStats = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        _lblOnlineCount = new Label
        {
            Text = "Bağlı Öğrenci: 0",
            AutoSize = true,
            ForeColor = Theme.Primary,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = new Padding(8, 5, 10, 0)
        };

        _lblSuspiciousCount = new Label
        {
            Text = "Şüpheli Uyarı: 0",
            AutoSize = true,
            ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = new Padding(8, 5, 14, 0)
        };

        var btnToggleLog = Theme.MakeButton("📋 Olay Günlüğü", Theme.Surface, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnToggleLog.Click += (_, _) =>
        {
            if (_mainSplit is not null) _mainSplit.Panel2Collapsed = !_mainSplit.Panel2Collapsed;
        };

        rightStats.Controls.AddRange(new Control[] { _lblOnlineCount, _lblSuspiciousCount, btnToggleLog });

        filterBar.Controls.Add(leftFilter);
        filterBar.Controls.Add(rightStats);

        // 3. Main Split (Left: Live Student Grid, Right: Activity Log)
        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 5,
            BackColor = Theme.Border,
            Panel1MinSize = 520,
            Panel2MinSize = 260
        };

        var gridHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };

        _gridPanel = new DoubleBufferedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Bg,
            Padding = new Padding(12)
        };

        _lblEmptyState = new Label
        {
            Text = "📡  Bağlı Öğrenci Bekleniyor...\n\nÖğrenci bilgisayarlarında OgrenciIstemci.exe uygulamasını çalıştırın.\nAynı ağdaki öğrenciler bu bilgisayarı otomatik bulur veya yukarıdaki IP ve PIN ile bağlanır.",
            ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 11.5f),
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg
        };

        gridHost.Controls.Add(_gridPanel);
        gridHost.Controls.Add(_lblEmptyState);
        _lblEmptyState.BringToFront();
        _mainSplit.Panel1.Controls.Add(gridHost);

        // Right Log Panel
        var logPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(8) };
        var lblLogHeader = new Label
        {
            Text = "Olay Günlüğü",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Theme.Text,
            Dock = DockStyle.Top,
            Height = 28
        };

        _logListView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = new Font("Segoe UI", 8.5f)
        };
        _logListView.Columns.Add("Saat", 62);
        _logListView.Columns.Add("Kaynak", 95);
        _logListView.Columns.Add("Olay", 220);
        logPanel.Resize += (_, _) =>
        {
            if (_logListView.Columns.Count == 3)
                _logListView.Columns[2].Width = Math.Max(140, _logListView.ClientSize.Width - 165);
        };

        logPanel.Controls.Add(_logListView);
        logPanel.Controls.Add(lblLogHeader);
        _mainSplit.Panel2.Controls.Add(logPanel);

        Controls.Add(_mainSplit);
        Controls.Add(filterBar);
        Controls.Add(topBar);

        // System Tray
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Yönetim Penceresini Göster", null, (_, _) => RestoreWindow());
        trayMenu.Items.Add("Öğrenci IP Adresini Kopyala", null, (_, _) => CopyLanAddress());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Sunucuyu Kapat ve Çık", null, (_, _) =>
        {
            _allowExit = true;
            Close();
        });

        _trayIcon = new NotifyIcon
        {
            Icon = CreateServerIcon(),
            Text = "Bilişim Sınıfı — Öğretmen Paneli",
            Visible = true,
            ContextMenuStrip = trayMenu
        };
        _trayIcon.DoubleClick += (_, _) => RestoreWindow();

        // Bind events
        _registry.OnStudentUpdated += HandleStudentUpdated;
        _registry.OnStudentRemoved += HandleStudentRemoved;
        _registry.OnFrameReceived += HandleFrameReceived;
        _registry.OnLogAdded += HandleLogAdded;

        Load += (_, _) =>
        {
            _mainSplit.SplitterDistance = Math.Max(600, ClientSize.Width - 340);
            RefreshHeaderInfo();
            foreach (var log in _registry.GetLogs())
                AddLogRow(log, appendAtBottom: true);
            foreach (var summary in _registry.GetAllSummaries())
                UpsertStudent(summary);
        };
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void RefreshHeaderInfo()
    {
        var cfg = _configStore.GetSnapshot();
        var ips = LanDiscoveryService.GetLocalIPv4Addresses();
        _lblLanIp.Text = $"Öğrenci IP: {ips.First()}:{cfg.Port}  (Kopyala)";
        _lblPin.Text = $"Sınıf PIN: {cfg.RoomPin}";
        _lblPin.Location = new Point(_lblLanIp.Right + 10, 30);
    }

    private void CopyLanAddress()
    {
        var cfg = _configStore.GetSnapshot();
        var ips = LanDiscoveryService.GetLocalIPv4Addresses();
        var addr = $"{ips.First()}:{cfg.Port}";
        Clipboard.SetText(addr);
        _trayIcon?.ShowBalloonTip(1800, "Kopyalandı", $"Öğrenci bağlantı adresi kopyalandı: {addr}", ToolTipIcon.Info);
    }

    private Size GetCurrentCardSize() => _cmbCardSize.SelectedIndex switch
    {
        0 => new Size(255, 235),
        2 => new Size(430, 345),
        _ => new Size(330, 280)
    };

    private void ApplyCardSizes()
    {
        var sz = GetCurrentCardSize();
        _gridPanel.SuspendLayout();
        foreach (var card in _cards.Values)
            card.Size = sz;
        _gridPanel.ResumeLayout();
    }

    private bool MatchesFilter(StudentSummaryDto s)
    {
        if (_cmbFilter.SelectedIndex == 1 && s.SuspiciousCount <= 0) return false;
        if (_cmbFilter.SelectedIndex == 2 && !s.IsLocked) return false;

        var q = _txtSearch.Text.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            bool match = s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                         s.MachineName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                         s.IpAddress.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                         s.UserName.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (!match) return false;
        }
        return true;
    }

    private void UpsertStudent(StudentSummaryDto summary)
    {
        _summaries[summary.StudentId] = summary;

        if (_cards.TryGetValue(summary.StudentId, out var existing))
        {
            existing.UpdateSummary(summary);
            existing.Visible = MatchesFilter(summary);
        }
        else
        {
            var card = new StudentCardControl(summary, GetCurrentCardSize());
            card.Visible = MatchesFilter(summary);
            card.OnViewRequested += OpenInspector;
            card.OnLockToggleRequested += async (sid, lockState) => await ToggleSingleLockAsync(sid, lockState);
            card.OnKillSuspiciousRequested += async sid =>
            {
                await _registry.SendEmptyToStudentAsync(sid, MessageTypes.KillSuspicious);
                _registry.AddLog("warn", summary.DisplayName, "Şüpheli işlemleri kapatma komutu gönderildi.");
            };

            if (_registry.TryGet(summary.StudentId, out var session) && session is not null)
            {
                var (jpeg, _, _) = session.GetLatestFrame();
                if (jpeg is { Length: > 0 })
                    card.UpdateFrame(jpeg);
            }

            _cards[summary.StudentId] = card;
            _gridPanel.Controls.Add(card);
        }

        UpdateCountersAndEmptyState();
    }

    private void RebuildVisibleGrid()
    {
        _gridPanel.SuspendLayout();
        foreach (var kvp in _cards)
        {
            if (_summaries.TryGetValue(kvp.Key, out var s))
                kvp.Value.Visible = MatchesFilter(s);
        }
        _gridPanel.ResumeLayout();
    }

    private void UpdateCountersAndEmptyState()
    {
        int total = _summaries.Count;
        int susp = _summaries.Values.Count(s => s.SuspiciousCount > 0);
        _lblOnlineCount.Text = $"Bağlı Öğrenci: {total}";
        _lblSuspiciousCount.Text = $"Şüpheli Uyarı: {susp}";
        _lblSuspiciousCount.ForeColor = susp > 0 ? Color.FromArgb(248, 113, 113) : Theme.Muted;
        _lblEmptyState.Visible = total == 0;
        _trayIcon.Text = $"Bilişim Sınıfı ({total} öğrenci, {susp} uyarı)";
    }

    private void OpenInspector(string studentId)
    {
        if (_openInspectors.TryGetValue(studentId, out var existing) && !existing.IsDisposed)
        {
            existing.BringToFront();
            existing.Activate();
            return;
        }

        if (!_summaries.TryGetValue(studentId, out var summary))
            return;

        var form = new StudentInspectForm(_registry, summary);
        _openInspectors[studentId] = form;
        form.FormClosed += (_, _) => _openInspectors.Remove(studentId);
        form.Show(this);
    }

    private async Task ToggleSingleLockAsync(string studentId, bool locked)
    {
        if (!_registry.TryGet(studentId, out var session) || session is null) return;
        session.IsLocked = locked;
        await _registry.SendToStudentAsync(studentId, MessageTypes.SetLockScreen, new LockScreenPayload
        {
            Locked = locked,
            Message = "Öğretmeniniz anlatım yapıyor. Lütfen tahtaya bakın."
        });
        _registry.NotifyStudentUpdated(session);
        _registry.AddLog("info", session.DisplayName, locked ? "Ekran kilitlendi." : "Ekran kilidi açıldı.");
    }

    private async Task BroadcastKillSuspiciousAsync()
    {
        var count = await _registry.BroadcastEmptyAsync(MessageTypes.KillSuspicious);
        _registry.AddLog("warn", "Tüm Sınıf", $"Şüpheli işlemleri kapatma komutu gönderildi ({count} öğrenci).");
    }

    private async Task BroadcastLockAsync(bool locked)
    {
        string msg = "Öğretmeniniz anlatım yapıyor. Lütfen tahtaya bakın.";
        if (locked)
        {
            using var dlg = new PromptDialog("Tüm Ekranları Kilitle", "Öğrencilerin ekranında görünecek mesaj:", msg, "Kilitle");
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (!string.IsNullOrWhiteSpace(dlg.InputValue))
                msg = dlg.InputValue.Trim();
        }

        foreach (var s in _registry.GetAllSummaries())
        {
            if (_registry.TryGet(s.StudentId, out var session) && session is not null)
            {
                session.IsLocked = locked;
                _registry.NotifyStudentUpdated(session);
            }
        }

        var count = await _registry.BroadcastAsync(MessageTypes.SetLockScreen, new LockScreenPayload
        {
            Locked = locked,
            Message = msg
        });
        _registry.AddLog("info", "Tüm Sınıf", locked
            ? $"Tüm ekranlar kilitlendi ({count} öğrenci)."
            : $"Tüm ekran kilitleri açıldı ({count} öğrenci).");
    }

    private async Task BroadcastAnnounceAsync()
    {
        using var dlg = new PromptDialog("Sınıfa Duyuru Gönder", "Duyuru mesajı:", "", "Gönder");
        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.InputValue))
            return;

        var count = await _registry.BroadcastAsync(MessageTypes.ShowAnnouncement, new AnnouncementPayload
        {
            Title = "Sınıf Duyurusu",
            Message = dlg.InputValue.Trim()
        });
        _registry.AddLog("info", "Tüm Sınıf", $"Duyuru gönderildi ({count} öğrenci): {dlg.InputValue.Trim()}");
    }

    private async Task BroadcastOpenUrlAsync()
    {
        using var dlg = new PromptDialog("Tüm Sınıfta Web Sitesi Aç", "Web Adresi (URL):", "https://", "Aç");
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (!Theme.TryNormalizeHttpUrl(dlg.InputValue, out var url))
        {
            MessageBox.Show("Geçerli bir http/https adresi girin.", "Geçersiz Adres",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var count = await _registry.BroadcastAsync(MessageTypes.OpenUrl, new OpenUrlPayload { Url = url });
        _registry.AddLog("info", "Tüm Sınıf", $"Web sitesi açıldı ({count} öğrenci): {url}");
    }

    private async Task OpenSettingsAsync()
    {
        using var dlg = new SettingsDialog(_configStore);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        RefreshHeaderInfo();
        if (dlg.PolicyChanged)
        {
            var policy = _configStore.GetPolicy();
            await _registry.BroadcastAsync(MessageTypes.UpdatePolicy, policy);
            _registry.AddLog("info", "Ayarlar",
                $"Şüpheli liste güncellendi ({policy.SuspiciousKeywords.Count} kural, Sınav Modu: {(policy.AutoKillSuspicious ? "AÇIK" : "KAPALI")}).");
        }
        if (dlg.PinChanged)
        {
            _registry.AddLog("info", "Güvenlik", "Sınıf PIN kodu güncellendi.");
        }
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch { }
    }

    private void HandleStudentUpdated(StudentSummaryDto summary)
    {
        RunOnUi(() => UpsertStudent(summary));
    }

    private void HandleStudentRemoved(string studentId)
    {
        RunOnUi(() =>
        {
            _summaries.Remove(studentId);
            if (_cards.Remove(studentId, out var card))
            {
                _gridPanel.Controls.Remove(card);
                card.Dispose();
            }
            UpdateCountersAndEmptyState();
        });
    }

    private void HandleFrameReceived(string studentId, int w, int h, byte[] jpeg)
    {
        RunOnUi(() =>
        {
            if (_cards.TryGetValue(studentId, out var card))
                card.UpdateFrame(jpeg);
        });
    }

    private void HandleLogAdded(ActivityLogEntry entry)
    {
        RunOnUi(() => AddLogRow(entry, appendAtBottom: false));
    }

    private void AddLogRow(ActivityLogEntry entry, bool appendAtBottom)
    {
        var item = new ListViewItem(entry.TimestampUtc.ToLocalTime().ToString("HH:mm:ss"));
        item.SubItems.Add(entry.Source);
        item.SubItems.Add(entry.Message);
        item.ForeColor = entry.Level switch
        {
            "danger" => Color.FromArgb(252, 165, 165),
            "warn" => Color.FromArgb(253, 224, 71),
            "success" => Color.FromArgb(134, 239, 172),
            _ => Theme.Text
        };

        if (appendAtBottom)
            _logListView.Items.Add(item);
        else
            _logListView.Items.Insert(0, item);

        while (_logListView.Items.Count > 150)
            _logListView.Items.RemoveAt(_logListView.Items.Count - 1);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
        {
            var res = MessageBox.Show(
                "Öğretmen panelini arka plana (sistem tepsisine) küçültmek ister misiniz?\n\n" +
                "• Evet: Tepsiye küçült (sunucu çalışmaya devam eder)\n" +
                "• Hayır: Sunucuyu kapat ve uygulamadan çık",
                "Sınıf Yönetimi",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (res == DialogResult.Cancel)
            {
                e.Cancel = true;
                return;
            }
            if (res == DialogResult.Yes)
            {
                e.Cancel = true;
                Hide();
                _trayIcon.ShowBalloonTip(2200, "Arka Planda Çalışıyor",
                    "Öğretmen sunucusu sistem tepsisinde aktif.", ToolTipIcon.Info);
                return;
            }
        }

        _registry.OnStudentUpdated -= HandleStudentUpdated;
        _registry.OnStudentRemoved -= HandleStudentRemoved;
        _registry.OnFrameReceived -= HandleFrameReceived;
        _registry.OnLogAdded -= HandleLogAdded;

        foreach (var insp in _openInspectors.Values.ToList())
        {
            try { insp.Close(); } catch { }
        }
        _openInspectors.Clear();

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _onExitRequested();
        base.OnFormClosing(e);
    }

    private static Icon CreateServerIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var bg = new SolidBrush(Theme.Primary);
        g.FillEllipse(bg, 2, 2, 28, 28);
        using var pen = new Pen(Color.White, 2.2f);
        g.DrawRectangle(pen, 8, 9, 16, 11);
        g.DrawLine(pen, 13, 23, 19, 23);
        g.DrawLine(pen, 16, 20, 16, 23);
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

    private sealed class DoubleBufferedFlowLayoutPanel : FlowLayoutPanel
    {
        public DoubleBufferedFlowLayoutPanel() => DoubleBuffered = true;
    }
}
