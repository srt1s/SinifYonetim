using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SinifYonetim.TeacherServer.Services;

namespace SinifYonetim.TeacherServer.UI;

public sealed class StudentCardControl : UserControl
{
    private readonly PictureBox _picScreen;
    private readonly Label _lblBadgeLeft;
    private readonly Label _lblBadgeRight;
    private readonly Label _lblName;
    private readonly Label _lblMeta;
    private readonly Label _lblSuspicious;
    private readonly Button _btnView;
    private readonly Button _btnLock;
    private readonly Button _btnKillSusp;

    private bool _isSuspicious;
    private bool _isLocked;

    public string StudentId { get; }

    public event Action<string>? OnViewRequested;
    public event Action<string, bool>? OnLockToggleRequested;
    public event Action<string>? OnKillSuspiciousRequested;

    public StudentCardControl(StudentSummaryDto summary, Size cardSize)
    {
        StudentId = summary.StudentId;
        DoubleBuffered = true;
        Size = cardSize;
        Margin = new Padding(8);
        BackColor = Theme.Surface;
        Padding = new Padding(1);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.Surface
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Screen preview
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Name
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Meta
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Suspicious strip
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38)); // Action buttons

        // Screen container
        var screenHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(5, 8, 17),
            Cursor = Cursors.Hand
        };

        _picScreen = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(5, 8, 17),
            Cursor = Cursors.Hand
        };
        _picScreen.Click += (_, _) => OnViewRequested?.Invoke(StudentId);

        _lblBadgeLeft = new Label
        {
            AutoSize = true,
            BackColor = Color.FromArgb(20, 35, 60),
            ForeColor = Color.FromArgb(134, 239, 172),
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Padding = new Padding(5, 2, 5, 2),
            Location = new Point(6, 6)
        };

        _lblBadgeRight = new Label
        {
            AutoSize = true,
            BackColor = Theme.Warn,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Padding = new Padding(5, 2, 5, 2),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Visible = false
        };

        screenHost.Controls.Add(_picScreen);
        screenHost.Controls.Add(_lblBadgeLeft);
        screenHost.Controls.Add(_lblBadgeRight);
        _lblBadgeLeft.BringToFront();
        _lblBadgeRight.BringToFront();
        screenHost.Resize += (_, _) =>
        {
            _lblBadgeRight.Location = new Point(screenHost.Width - _lblBadgeRight.Width - 6, 6);
        };

        _lblName = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Height = 22,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Theme.Text,
            Padding = new Padding(8, 4, 8, 0)
        };

        _lblMeta = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Height = 19,
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = Theme.Muted,
            Padding = new Padding(8, 0, 8, 2)
        };

        _lblSuspicious = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Height = 22,
            BackColor = Theme.DangerBg,
            ForeColor = Color.FromArgb(252, 165, 165),
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Padding = new Padding(8, 3, 8, 3),
            Visible = false
        };

        var actionsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(6, 4, 6, 6),
            BackColor = Theme.Surface
        };
        actionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        actionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        actionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));

        _btnView = Theme.MakeButton("İzle / Yönet", Theme.Primary, 0, 26, new Font("Segoe UI", 8.2f, FontStyle.Bold));
        _btnView.Dock = DockStyle.Fill;
        _btnView.Margin = new Padding(2, 0, 2, 0);
        _btnView.Click += (_, _) => OnViewRequested?.Invoke(StudentId);

        _btnLock = Theme.MakeButton("Kilitle", Theme.Surface2, 0, 26, new Font("Segoe UI", 8.2f, FontStyle.Bold));
        _btnLock.Dock = DockStyle.Fill;
        _btnLock.Margin = new Padding(2, 0, 2, 0);
        _btnLock.Click += (_, _) => OnLockToggleRequested?.Invoke(StudentId, !_isLocked);

        _btnKillSusp = Theme.MakeButton("Kapat", Theme.Danger, 0, 26, new Font("Segoe UI", 8.2f, FontStyle.Bold));
        _btnKillSusp.Dock = DockStyle.Fill;
        _btnKillSusp.Margin = new Padding(2, 0, 2, 0);
        _btnKillSusp.Visible = false;
        _btnKillSusp.Click += (_, _) => OnKillSuspiciousRequested?.Invoke(StudentId);

        actionsPanel.Controls.Add(_btnView, 0, 0);
        actionsPanel.Controls.Add(_btnLock, 1, 0);
        actionsPanel.Controls.Add(_btnKillSusp, 2, 0);

        root.Controls.Add(screenHost, 0, 0);
        root.Controls.Add(_lblName, 0, 1);
        root.Controls.Add(_lblMeta, 0, 2);
        root.Controls.Add(_lblSuspicious, 0, 3);
        root.Controls.Add(actionsPanel, 0, 4);

        Controls.Add(root);
        UpdateSummary(summary);
    }

    public void UpdateSummary(StudentSummaryDto s)
    {
        _isSuspicious = s.SuspiciousCount > 0;
        _isLocked = s.IsLocked;

        BackColor = _isSuspicious ? Theme.Danger : Theme.Border;
        _lblName.Text = s.DisplayName;
        _lblMeta.Text = $"{s.MachineName} • {s.IpAddress} • {s.ProcessCount} işlem";

        if (_isSuspicious)
        {
            _lblBadgeLeft.Text = $"⚠ {s.SuspiciousCount} Şüpheli";
            _lblBadgeLeft.BackColor = Theme.Danger;
            _lblBadgeLeft.ForeColor = Color.White;
            _lblSuspicious.Text = "⚠ Şüpheli: " + string.Join(", ", s.SuspiciousNames);
            _lblSuspicious.Visible = true;
            _btnKillSusp.Visible = true;
        }
        else
        {
            _lblBadgeLeft.Text = "● Çevrimiçi";
            _lblBadgeLeft.BackColor = Color.FromArgb(20, 35, 60);
            _lblBadgeLeft.ForeColor = Color.FromArgb(134, 239, 172);
            _lblSuspicious.Visible = false;
            _btnKillSusp.Visible = false;
        }

        _lblBadgeRight.Text = "🔒 Kilitli";
        _lblBadgeRight.Visible = _isLocked;
        if (_lblBadgeRight.Parent is not null)
            _lblBadgeRight.Location = new Point(_lblBadgeRight.Parent.Width - _lblBadgeRight.Width - 6, 6);

        _btnLock.Text = _isLocked ? "Aç" : "Kilitle";
        _btnLock.BackColor = _isLocked ? Theme.Warn : Theme.Surface2;
    }

    public void UpdateFrame(byte[] jpegBytes)
    {
        try
        {
            using var ms = new MemoryStream(jpegBytes);
            using var img = Image.FromStream(ms);
            var clone = new Bitmap(img);
            var old = _picScreen.Image;
            _picScreen.Image = clone;
            old?.Dispose();
        }
        catch
        {
            // Ignore transient malformed frame
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var old = _picScreen.Image;
            _picScreen.Image = null;
            old?.Dispose();
        }
        base.Dispose(disposing);
    }
}
