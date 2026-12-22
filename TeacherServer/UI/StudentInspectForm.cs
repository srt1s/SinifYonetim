using System.Drawing;
using System.Windows.Forms;
using SinifYonetim.Shared;
using SinifYonetim.TeacherServer.Services;

namespace SinifYonetim.TeacherServer.UI;

public sealed class StudentInspectForm : Form
{
    private readonly StudentRegistry _registry;
    private readonly string _studentId;

    private readonly Label _lblMeta;
    private readonly Button _btnToggleControl;
    private readonly Button _btnLock;
    private readonly Button _btnToggleProcs;
    private readonly Button _btnFullscreen;
    private readonly Panel _controlBar;
    private readonly TextBox _txtRemoteText;
    private readonly SplitContainer _split;
    private readonly RemoteScreenPanel _screenPanel;

    private readonly Label _lblProcTitle;
    private readonly TextBox _txtProcSearch;
    private readonly CheckBox _chkOnlyWindows;
    private readonly CheckBox _chkOnlySuspicious;
    private readonly DataGridView _gridProcs;
    private readonly Button _btnKillSelected;

    private List<ProcessInfoDto> _allProcesses = new();
    private bool _isLocked;
    private bool _isFullscreen;
    private FormWindowState _prevWindowState;
    private FormBorderStyle _prevBorderStyle;

    public StudentInspectForm(StudentRegistry registry, StudentSummaryDto initialSummary)
    {
        _registry = registry;
        _studentId = initialSummary.StudentId;
        _isLocked = initialSummary.IsLocked;

        Text = $"{initialSummary.DisplayName} — Canlı İzleme ve Yönetim";
        Size = new Size(1280, 780);
        MinimumSize = new Size(920, 560);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);

        // Header toolbar
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = Theme.Surface2,
            Padding = new Padding(12, 10, 12, 10)
        };

        _lblMeta = new Label
        {
            AutoSize = true,
            ForeColor = Theme.Text,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Location = new Point(12, 16)
        };

        var headerBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent
        };

        _btnToggleControl = Theme.MakeButton("🖱 Uzaktan Kontrol: KAPALI", Theme.Surface, 0, 34);
        _btnToggleControl.Click += (_, _) => ToggleRemoteControl();

        _btnLock = Theme.MakeButton(_isLocked ? "🔓 Kilidi Aç" : "🔒 Kilitle", Theme.Surface, 0, 34);
        _btnLock.Click += async (_, _) => await ToggleLockAsync();

        var btnAnnounce = Theme.MakeButton("📢 Duyuru", Theme.Surface, 0, 34);
        btnAnnounce.Click += async (_, _) => await SendAnnouncementAsync();

        var btnOpenUrl = Theme.MakeButton("🌐 Site Aç", Theme.Surface, 0, 34);
        btnOpenUrl.Click += async (_, _) => await SendOpenUrlAsync();

        _btnToggleProcs = Theme.MakeButton("📊 İşlemler", Theme.Surface, 0, 34);
        _btnToggleProcs.Click += (_, _) =>
        {
            if (_split is not null) _split.Panel2Collapsed = !_split.Panel2Collapsed;
        };

        _btnFullscreen = Theme.MakeButton("⛶ Tam Ekran", Theme.Surface, 0, 34);
        _btnFullscreen.Click += (_, _) => ToggleFullscreen();

        headerBtns.Controls.AddRange(new Control[]
        {
            _btnToggleControl, _btnLock, btnAnnounce, btnOpenUrl, _btnToggleProcs, _btnFullscreen
        });

        topBar.Controls.Add(_lblMeta);
        topBar.Controls.Add(headerBtns);

        // Active Remote Control Bar
        _controlBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(20, 60, 42),
            Padding = new Padding(12, 6, 12, 6),
            Visible = false
        };

        var lblControlInfo = new Label
        {
            Text = "● CANLI KONTROL AKTİF — Ekran üzerine tıklayıp fare/klavye ile yönetebilirsiniz",
            ForeColor = Color.FromArgb(134, 239, 172),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(12, 13)
        };

        var shortcutsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent
        };

        var btnAltTab = Theme.MakeButton("Alt+Tab", Theme.Surface2, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnAltTab.Click += (_, _) => SendShortcut("alt_tab");

        var btnWinD = Theme.MakeButton("Win+D", Theme.Surface2, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnWinD.Click += (_, _) => SendShortcut("win_d");

        var btnEsc = Theme.MakeButton("Esc", Theme.Surface2, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnEsc.Click += (_, _) => SendShortcut("esc");

        var btnAltF4 = Theme.MakeButton("Alt+F4", Theme.Danger, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnAltF4.Click += (_, _) => SendShortcut("alt_f4");

        _txtRemoteText = Theme.MakeTextBox("Türkçe metin gönder...", 175);
        _txtRemoteText.Margin = new Padding(6, 3, 2, 0);
        _txtRemoteText.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                SendRemoteText();
            }
        };

        var btnSendText = Theme.MakeButton("Gönder", Theme.Primary, 0, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnSendText.Click += (_, _) => SendRemoteText();

        shortcutsFlow.Controls.AddRange(new Control[]
        {
            btnAltTab, btnWinD, btnEsc, btnAltF4, _txtRemoteText, btnSendText
        });

        _controlBar.Controls.Add(lblControlInfo);
        _controlBar.Controls.Add(shortcutsFlow);

        // Main SplitContainer (Left: Live Remote Screen, Right: Process Manager)
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 5,
            BackColor = Theme.Border,
            Panel1MinSize = 400,
            Panel2MinSize = 340
        };

        _screenPanel = new RemoteScreenPanel { Dock = DockStyle.Fill };
        _screenPanel.OnInputGenerated += input =>
        {
            _ = _registry.SendToStudentAsync(_studentId, MessageTypes.InputEvent, input);
        };
        _split.Panel1.Controls.Add(_screenPanel);

        // Right Process Manager Panel
        var procRoot = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Padding = new Padding(10)
        };

        var procHeader = new Panel { Dock = DockStyle.Top, Height = 36 };
        _lblProcTitle = new Label
        {
            Text = "Çalışan İşlemler (0)",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(0, 7)
        };

        var btnRefresh = Theme.MakeButton("↻ Yenile", Theme.Surface2, 82, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Click += async (_, _) => await _registry.SendEmptyToStudentAsync(_studentId, MessageTypes.RequestProcessList);

        var btnKillAllSusp = Theme.MakeButton("⚡ Şüphelileri Kapat", Theme.Danger, 138, 28, new Font("Segoe UI", 8.5f, FontStyle.Bold));
        btnKillAllSusp.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnKillAllSusp.Click += async (_, _) =>
        {
            await _registry.SendEmptyToStudentAsync(_studentId, MessageTypes.KillSuspicious);
            _registry.AddLog("warn", Text, "Tüm şüpheli işlemleri kapatma komutu gönderildi.");
        };

        procHeader.Controls.AddRange(new Control[] { _lblProcTitle, btnRefresh, btnKillAllSusp });
        procHeader.Resize += (_, _) =>
        {
            btnKillAllSusp.Location = new Point(procHeader.Width - btnKillAllSusp.Width, 3);
            btnRefresh.Location = new Point(btnKillAllSusp.Left - btnRefresh.Width - 6, 3);
        };

        var procFilterPanel = new Panel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(0, 4, 0, 4) };
        _txtProcSearch = Theme.MakeTextBox("İşlem adı, pencere başlığı veya PID ara...", 300);
        _txtProcSearch.Dock = DockStyle.Top;
        _txtProcSearch.TextChanged += (_, _) => RefreshProcessGrid();

        var chkRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        _chkOnlyWindows = new CheckBox
        {
            Text = "Sadece Açık Pencereler",
            Checked = true,
            AutoSize = true,
            ForeColor = Theme.Muted,
            Margin = new Padding(0, 4, 12, 0)
        };
        _chkOnlyWindows.CheckedChanged += (_, _) => RefreshProcessGrid();

        _chkOnlySuspicious = new CheckBox
        {
            Text = "Sadece Şüpheliler",
            Checked = false,
            AutoSize = true,
            ForeColor = Color.FromArgb(252, 165, 165),
            Margin = new Padding(0, 4, 0, 0)
        };
        _chkOnlySuspicious.CheckedChanged += (_, _) => RefreshProcessGrid();

        chkRow.Controls.AddRange(new Control[] { _chkOnlyWindows, _chkOnlySuspicious });
        procFilterPanel.Controls.Add(_txtProcSearch);
        procFilterPanel.Controls.Add(chkRow);

        _gridProcs = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            AutoGenerateColumns = false,
            BackgroundColor = Theme.Bg,
            GridColor = Theme.Border,
            BorderStyle = BorderStyle.FixedSingle,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 30
        };

        _gridProcs.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Surface2,
            ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            SelectionBackColor = Theme.Surface2
        };

        _gridProcs.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            SelectionBackColor = Color.FromArgb(30, 58, 108),
            SelectionForeColor = Color.White,
            Font = new Font("Segoe UI", 8.8f)
        };

        _gridProcs.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Uygulama", Width = 120 });
        _gridProcs.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Pencere / Kural", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridProcs.Columns.Add(new DataGridViewTextBoxColumn { Name = "Pid", HeaderText = "PID", Width = 56 });
        _gridProcs.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mem", HeaderText = "RAM", Width = 62 });

        _gridProcs.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await KillSelectedProcessAsync();
        };

        var procFooter = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 6, 0, 0) };
        _btnKillSelected = Theme.MakeButton("Seçili İşlemi Kapat", Theme.Danger, 0, 34);
        _btnKillSelected.Dock = DockStyle.Fill;
        _btnKillSelected.Click += async (_, _) => await KillSelectedProcessAsync();
        procFooter.Controls.Add(_btnKillSelected);

        procRoot.Controls.Add(_gridProcs);
        procRoot.Controls.Add(procFilterPanel);
        procRoot.Controls.Add(procHeader);
        procRoot.Controls.Add(procFooter);

        _split.Panel2.Controls.Add(procRoot);

        Controls.Add(_split);
        Controls.Add(_controlBar);
        Controls.Add(topBar);

        UpdateHeaderSummary(initialSummary);

        // Subscribe to registry events
        _registry.OnFrameReceived += HandleFrameReceived;
        _registry.OnProcessesUpdated += HandleProcessesUpdated;
        _registry.OnStudentUpdated += HandleStudentUpdated;
        _registry.OnStudentRemoved += HandleStudentRemoved;

        Load += async (_, _) =>
        {
            _split.SplitterDistance = Math.Max(420, ClientSize.Width - 430);

            // Load cached frame & processes immediately
            if (_registry.TryGet(_studentId, out var session) && session is not null)
            {
                var (jpeg, _, _) = session.GetLatestFrame();
                if (jpeg is { Length: > 0 })
                    _screenPanel.SetFrame(jpeg);
                _allProcesses = session.GetProcesses();
                RefreshProcessGrid();
            }

            await _registry.SetFocusedStudentAsync(_studentId);
        };
    }

    private void UpdateHeaderSummary(StudentSummaryDto s)
    {
        _isLocked = s.IsLocked;
        Text = $"{s.DisplayName} — Canlı İzleme ve Yönetim";
        _lblMeta.Text = $"{s.DisplayName}  •  {s.MachineName} ({s.UserName})  •  {s.IpAddress}  •  {s.ScreenWidth}x{s.ScreenHeight}";
        _btnLock.Text = _isLocked ? "🔓 Kilidi Aç" : "🔒 Kilitle";
        _btnLock.BackColor = _isLocked ? Theme.Warn : Theme.Surface;
    }

    private void ToggleRemoteControl()
    {
        _screenPanel.RemoteControlEnabled = !_screenPanel.RemoteControlEnabled;
        bool active = _screenPanel.RemoteControlEnabled;
        _btnToggleControl.Text = active ? "🖱 Uzaktan Kontrol: AÇIK" : "🖱 Uzaktan Kontrol: KAPALI";
        _btnToggleControl.BackColor = active ? Theme.Success : Theme.Surface;
        _controlBar.Visible = active;
        _screenPanel.Cursor = active ? Cursors.Cross : Cursors.Default;
        _screenPanel.Invalidate();
        if (active) _screenPanel.Focus();
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _prevBorderStyle = FormBorderStyle;
            _prevWindowState = WindowState;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            _btnFullscreen.Text = "⛶ Normal Boyut";
            _isFullscreen = true;
        }
        else
        {
            FormBorderStyle = _prevBorderStyle;
            WindowState = _prevWindowState;
            _btnFullscreen.Text = "⛶ Tam Ekran";
            _isFullscreen = false;
        }
    }

    private void SendShortcut(string shortcutName)
    {
        if (!_screenPanel.RemoteControlEnabled) return;
        _ = _registry.SendToStudentAsync(_studentId, MessageTypes.InputEvent, new InputEventPayload
        {
            Kind = "shortcut",
            Text = shortcutName
        });
        _screenPanel.Focus();
    }

    private void SendRemoteText()
    {
        if (!_screenPanel.RemoteControlEnabled) return;
        var text = _txtRemoteText.Text;
        if (string.IsNullOrEmpty(text)) return;
        _ = _registry.SendToStudentAsync(_studentId, MessageTypes.InputEvent, new InputEventPayload
        {
            Kind = "text_input",
            Text = text
        });
        _txtRemoteText.Clear();
        _screenPanel.Focus();
    }

    private async Task ToggleLockAsync()
    {
        if (!_registry.TryGet(_studentId, out var session) || session is null) return;
        var nextLock = !session.IsLocked;
        session.IsLocked = nextLock;
        await _registry.SendToStudentAsync(_studentId, MessageTypes.SetLockScreen, new LockScreenPayload
        {
            Locked = nextLock,
            Message = "Öğretmeniniz anlatım yapıyor. Lütfen tahtaya bakın."
        });
        _registry.NotifyStudentUpdated(session);
        _registry.AddLog("info", session.DisplayName, nextLock ? "Ekran kilitlendi." : "Ekran kilidi açıldı.");
    }

    private async Task SendAnnouncementAsync()
    {
        using var dlg = new PromptDialog("Öğrenciye Duyuru Gönder", "Mesaj:", "", "Gönder");
        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.InputValue))
            return;
        await _registry.SendToStudentAsync(_studentId, MessageTypes.ShowAnnouncement, new AnnouncementPayload
        {
            Title = "Öğretmen Mesajı",
            Message = dlg.InputValue.Trim()
        });
        _registry.AddLog("info", _studentId, $"Duyuru gönderildi: {dlg.InputValue.Trim()}");
    }

    private async Task SendOpenUrlAsync()
    {
        using var dlg = new PromptDialog("Öğrencide Web Sitesi Aç", "Web Adresi (URL):", "https://", "Aç");
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (!Theme.TryNormalizeHttpUrl(dlg.InputValue, out var url))
        {
            MessageBox.Show("Lütfen geçerli bir http/https adresi girin.", "Geçersiz Adres",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await _registry.SendToStudentAsync(_studentId, MessageTypes.OpenUrl, new OpenUrlPayload { Url = url });
        _registry.AddLog("info", _studentId, $"Site açma komutu: {url}");
    }

    private async Task KillSelectedProcessAsync()
    {
        if (_gridProcs.SelectedRows.Count == 0) return;
        if (_gridProcs.SelectedRows[0].Tag is not ProcessInfoDto proc) return;

        if (proc.IsProtected)
        {
            MessageBox.Show($"'{proc.Name}' korumalı bir Windows sistem işlemidir ve kapatılamaz.",
                "Korumalı İşlem", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await _registry.SendToStudentAsync(_studentId, MessageTypes.KillProcess, new KillProcessPayload
        {
            Pid = proc.Pid,
            ProcessName = proc.Name,
            KillTree = true
        });
        _registry.AddLog("warn", Text, $"İşlem kapatma komutu gönderildi: {proc.Name} (PID {proc.Pid})");
    }

    private void RefreshProcessGrid()
    {
        var q = _txtProcSearch.Text.Trim();
        var onlyWin = _chkOnlyWindows.Checked;
        var onlySusp = _chkOnlySuspicious.Checked;

        int? selectedPid = _gridProcs.SelectedRows.Count > 0 && _gridProcs.SelectedRows[0].Tag is ProcessInfoDto cur
            ? cur.Pid
            : null;

        var filtered = _allProcesses
            .Where(p =>
            {
                if (onlyWin && !p.HasWindow && !p.IsSuspicious) return false;
                if (onlySusp && !p.IsSuspicious) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                               p.WindowTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                               p.Pid.ToString().Contains(q, StringComparison.OrdinalIgnoreCase);
                    if (!hit) return false;
                }
                return true;
            })
            .OrderByDescending(p => p.IsSuspicious)
            .ThenByDescending(p => p.HasWindow)
            .ThenByDescending(p => p.MemoryMb)
            .ToList();

        _lblProcTitle.Text = $"Çalışan İşlemler ({filtered.Count} / {_allProcesses.Count})";

        _gridProcs.SuspendLayout();
        _gridProcs.Rows.Clear();
        foreach (var p in filtered)
        {
            string desc = p.WindowTitle;
            if (p.IsSuspicious && !string.IsNullOrEmpty(p.MatchedRule))
                desc = string.IsNullOrEmpty(desc) ? $"⚠ Şüpheli [{p.MatchedRule}]" : $"⚠ [{p.MatchedRule}] {desc}";
            else if (p.IsProtected)
                desc = string.IsNullOrEmpty(desc) ? "(Korumalı Sistem)" : desc;

            int idx = _gridProcs.Rows.Add(p.Name, desc, p.Pid, $"{p.MemoryMb:0} MB");
            var row = _gridProcs.Rows[idx];
            row.Tag = p;

            if (p.IsSuspicious)
            {
                row.DefaultCellStyle.BackColor = Theme.DangerBg;
                row.DefaultCellStyle.ForeColor = Color.FromArgb(254, 202, 202);
            }
            else if (p.IsProtected)
            {
                row.DefaultCellStyle.ForeColor = Theme.Muted;
            }

            if (selectedPid.HasValue && p.Pid == selectedPid.Value)
                row.Selected = true;
        }
        _gridProcs.ResumeLayout();
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch { }
    }

    private void HandleFrameReceived(string sid, int w, int h, byte[] jpeg)
    {
        if (!string.Equals(sid, _studentId, StringComparison.OrdinalIgnoreCase)) return;
        RunOnUi(() => _screenPanel.SetFrame(jpeg));
    }

    private void HandleProcessesUpdated(string sid, List<ProcessInfoDto> procs)
    {
        if (!string.Equals(sid, _studentId, StringComparison.OrdinalIgnoreCase)) return;
        RunOnUi(() =>
        {
            _allProcesses = procs;
            RefreshProcessGrid();
        });
    }

    private void HandleStudentUpdated(StudentSummaryDto summary)
    {
        if (!string.Equals(summary.StudentId, _studentId, StringComparison.OrdinalIgnoreCase)) return;
        RunOnUi(() => UpdateHeaderSummary(summary));
    }

    private void HandleStudentRemoved(string sid)
    {
        if (!string.Equals(sid, _studentId, StringComparison.OrdinalIgnoreCase)) return;
        RunOnUi(() =>
        {
            MessageBox.Show("Öğrencinin bağlantısı kesildi.", "Bağlantı Kesildi",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        });
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _registry.OnFrameReceived -= HandleFrameReceived;
        _registry.OnProcessesUpdated -= HandleProcessesUpdated;
        _registry.OnStudentUpdated -= HandleStudentUpdated;
        _registry.OnStudentRemoved -= HandleStudentRemoved;
        _ = _registry.SetFocusedStudentAsync(null);
        base.OnFormClosed(e);
    }
}
