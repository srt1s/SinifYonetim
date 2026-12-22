using System.Drawing;
using System.Windows.Forms;
using SinifYonetim.StudentAgent.Services;

namespace SinifYonetim.StudentAgent.UI;

public sealed class SettingsForm : Form
{
    private readonly AgentConfigStore _configStore;
    private readonly TextBox _txtDisplayName;
    private readonly TextBox _txtHost;
    private readonly NumericUpDown _numPort;
    private readonly TextBox _txtPin;
    private readonly CheckBox _chkAutoDiscover;
    private readonly Label _lblStatus;

    public SettingsForm(AgentConfigStore configStore, string currentStatus)
    {
        _configStore = configStore;
        var cfg = _configStore.GetSnapshot();

        Text = "Sınıf Yönetimi — Öğrenci Ayarları";
        Size = new Size(440, 395);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(15, 23, 42);
        ForeColor = Color.FromArgb(241, 245, 249);
        Font = new Font("Segoe UI", 9.5f);

        var title = new Label
        {
            Text = "Öğrenci İstemci Ayarları",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.FromArgb(56, 189, 248),
            Location = new Point(20, 14),
            AutoSize = true
        };

        _lblStatus = new Label
        {
            Text = $"Durum: {currentStatus}",
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(20, 44),
            Size = new Size(385, 22)
        };

        int y = 78;
        Controls.Add(MakeLabel("Öğrenci / Masa Adı:", 20, y));
        _txtDisplayName = MakeTextBox(cfg.DisplayName, 20, y + 22, 385);

        y += 58;
        _chkAutoDiscover = new CheckBox
        {
            Text = "Ağdaki öğretmen bilgisayarını otomatik bul (Önerilen)",
            Checked = cfg.AutoDiscover,
            Location = new Point(20, y),
            Size = new Size(385, 24),
            ForeColor = Color.FromArgb(226, 232, 240)
        };

        y += 32;
        Controls.Add(MakeLabel("Öğretmen IP Adresi:", 20, y));
        _txtHost = MakeTextBox(cfg.TeacherHost, 20, y + 22, 210);

        Controls.Add(MakeLabel("Port:", 240, y));
        _numPort = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 65535,
            Value = Math.Clamp(cfg.TeacherPort, 1, 65535),
            Location = new Point(240, y + 22),
            Size = new Size(75, 26),
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.White
        };

        var btnScan = new Button
        {
            Text = "Tara",
            Location = new Point(323, y + 21),
            Size = new Size(82, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(51, 65, 85),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        btnScan.FlatAppearance.BorderSize = 0;
        btnScan.Click += async (_, _) =>
        {
            btnScan.Enabled = false;
            btnScan.Text = "...";
            try
            {
                var found = await LanDiscoveryClient.DiscoverAsync(CancellationToken.None, 2000);
                if (found is not null)
                {
                    _txtHost.Text = found.Host;
                    _numPort.Value = Math.Clamp(found.Port, 1, 65535);
                    _lblStatus.Text = $"Bulundu: {found.ServerName} ({found.Host}:{found.Port})";
                }
                else
                {
                    _lblStatus.Text = "Ağda öğretmen sunucusu bulunamadı.";
                }
            }
            finally
            {
                btnScan.Enabled = true;
                btnScan.Text = "Tara";
            }
        };

        y += 60;
        Controls.Add(MakeLabel("Sınıf PIN Kodu:", 20, y));
        _txtPin = MakeTextBox(cfg.RoomPin, 20, y + 22, 180);

        var btnSave = new Button
        {
            Text = "Kaydet ve Bağlan",
            DialogResult = DialogResult.OK,
            Location = new Point(245, 305),
            Size = new Size(160, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(14, 165, 233),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnSave.FlatAppearance.BorderSize = 0;
        btnSave.Click += (_, _) =>
        {
            var current = _configStore.GetSnapshot();
            current.DisplayName = string.IsNullOrWhiteSpace(_txtDisplayName.Text)
                ? Environment.MachineName
                : _txtDisplayName.Text.Trim();
            current.TeacherHost = _txtHost.Text.Trim();
            current.TeacherPort = (int)_numPort.Value;
            current.RoomPin = _txtPin.Text.Trim();
            current.AutoDiscover = _chkAutoDiscover.Checked;
            _configStore.Update(current);
        };

        var btnCancel = new Button
        {
            Text = "İptal",
            DialogResult = DialogResult.Cancel,
            Location = new Point(150, 305),
            Size = new Size(85, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(51, 65, 85),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        Controls.AddRange(new Control[]
        {
            title, _lblStatus, _txtDisplayName, _chkAutoDiscover,
            _txtHost, _numPort, btnScan, _txtPin, btnCancel, btnSave
        });

        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    private static Label MakeLabel(string text, int x, int y) => new()
    {
        Text = text,
        Location = new Point(x, y),
        AutoSize = true,
        ForeColor = Color.FromArgb(148, 163, 184)
    };

    private static TextBox MakeTextBox(string value, int x, int y, int width) => new()
    {
        Text = value,
        Location = new Point(x, y),
        Size = new Size(width, 26),
        BackColor = Color.FromArgb(30, 41, 59),
        ForeColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };
}
