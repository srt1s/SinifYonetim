using System.Drawing;
using System.Windows.Forms;
using SinifYonetim.Shared;
using SinifYonetim.TeacherServer.Services;

namespace SinifYonetim.TeacherServer.UI;

public sealed class SettingsDialog : Form
{
    private readonly ConfigStore _configStore;
    private readonly TextBox _txtPin;
    private readonly CheckBox _chkAutoKill;
    private readonly TextBox _txtNewKeyword;
    private readonly ListBox _lstKeywords;

    public bool PolicyChanged { get; private set; }
    public bool PinChanged { get; private set; }

    public SettingsDialog(ConfigStore configStore)
    {
        _configStore = configStore;
        var cfg = _configStore.GetSnapshot();

        Text = "Ayarlar ve Şüpheli Uygulama Listesi";
        Size = new Size(560, 560);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);

        int y = 16;

        // PIN Section
        var lblPinTitle = new Label
        {
            Text = "Sınıf Güvenlik PIN Kodu",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Theme.Primary,
            Location = new Point(20, y),
            AutoSize = true
        };
        y += 26;

        _txtPin = Theme.MakeTextBox("En az 3 karakter", 220);
        _txtPin.Text = cfg.RoomPin;
        _txtPin.Location = new Point(20, y);

        var lblPortInfo = new Label
        {
            Text = $"Dinlenen Port: {cfg.Port}",
            ForeColor = Theme.Muted,
            Location = new Point(256, y + 4),
            AutoSize = true
        };

        y += 40;

        // Auto-kill Exam Mode
        var lblExamTitle = new Label
        {
            Text = "Otomatik Şüpheli Engelleme (Sınav Modu)",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Theme.Primary,
            Location = new Point(20, y),
            AutoSize = true
        };
        y += 26;

        _chkAutoKill = new CheckBox
        {
            Text = "Listedeki bir uygulama açıldığında öğrenci bilgisayarında otomatik kapat",
            Checked = cfg.AutoKillSuspicious,
            Location = new Point(20, y),
            Size = new Size(505, 26),
            ForeColor = Theme.Text
        };
        y += 38;

        // Keywords Section
        var lblKwTitle = new Label
        {
            Text = "Şüpheli / Yasaklı Uygulama Anahtar Kelimeleri",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Theme.Primary,
            Location = new Point(20, y),
            AutoSize = true
        };
        y += 24;

        var lblKwHint = new Label
        {
            Text = "İşlem adı veya pencere başlığı bu kelimelerden birini içerirse şüpheli işaretlenir.",
            ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 8.5f),
            Location = new Point(20, y),
            AutoSize = true
        };
        y += 24;

        _txtNewKeyword = Theme.MakeTextBox("Örn: steam, discord, youtube, cheat...", 395);
        _txtNewKeyword.Location = new Point(20, y);
        _txtNewKeyword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AddKeywordsFromBox();
            }
        };

        var btnAdd = Theme.MakeButton("+ Ekle", Theme.Primary, 100, 28);
        btnAdd.Location = new Point(425, y - 1);
        btnAdd.Click += (_, _) => AddKeywordsFromBox();
        y += 36;

        _lstKeywords = new ListBox
        {
            Location = new Point(20, y),
            Size = new Size(505, 200),
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            SelectionMode = SelectionMode.MultiExtended,
            Font = new Font("Segoe UI", 9.5f)
        };
        foreach (var kw in cfg.SuspiciousKeywords)
            _lstKeywords.Items.Add(kw);
        y += 208;

        var btnRemove = Theme.MakeButton("Seçileni Sil", Theme.Danger, 120, 30);
        btnRemove.Location = new Point(20, y);
        btnRemove.Click += (_, _) =>
        {
            var selected = _lstKeywords.SelectedItems.Cast<object>().ToList();
            foreach (var item in selected)
                _lstKeywords.Items.Remove(item);
        };

        var btnDefaults = Theme.MakeButton("Varsayılanları Yükle", Theme.Surface2, 165, 30);
        btnDefaults.Location = new Point(148, y);
        btnDefaults.Click += (_, _) =>
        {
            _lstKeywords.Items.Clear();
            foreach (var kw in ProtocolConstants.DefaultSuspiciousKeywords)
                _lstKeywords.Items.Add(kw);
        };

        y += 46;
        var btnCancel = Theme.MakeButton("İptal", Theme.Surface2, 95, 36);
        btnCancel.Location = new Point(240, y);
        btnCancel.DialogResult = DialogResult.Cancel;

        var btnSave = Theme.MakeButton("Kaydet ve Sınıfa Uygula", Theme.Success, 180, 36);
        btnSave.Location = new Point(345, y);
        btnSave.Click += (_, _) =>
        {
            var newPin = _txtPin.Text.Trim();
            if (newPin.Length < 3)
            {
                MessageBox.Show("Sınıf PIN kodu en az 3 karakter olmalıdır.", "Geçersiz PIN",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!string.Equals(newPin, cfg.RoomPin, StringComparison.Ordinal))
            {
                _configStore.UpdatePin(newPin);
                PinChanged = true;
            }

            var keywords = _lstKeywords.Items.Cast<string>().ToList();
            _configStore.UpdatePolicy(keywords, _chkAutoKill.Checked);
            PolicyChanged = true;

            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.AddRange(new Control[]
        {
            lblPinTitle, _txtPin, lblPortInfo,
            lblExamTitle, _chkAutoKill,
            lblKwTitle, lblKwHint, _txtNewKeyword, btnAdd,
            _lstKeywords, btnRemove, btnDefaults,
            btnCancel, btnSave
        });
        CancelButton = btnCancel;
    }

    private void AddKeywordsFromBox()
    {
        var raw = _txtNewKeyword.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kw = part.ToLowerInvariant();
            bool exists = _lstKeywords.Items.Cast<string>()
                .Any(x => x.Equals(kw, StringComparison.OrdinalIgnoreCase));
            if (!exists)
                _lstKeywords.Items.Add(kw);
        }
        _txtNewKeyword.Clear();
    }
}
