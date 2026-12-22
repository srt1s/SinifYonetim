using System.Drawing;
using System.Windows.Forms;

namespace SinifYonetim.StudentAgent.UI;

public sealed class ScreenLockForm : Form
{
    private readonly Label _lblMessage;

    public ScreenLockForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(11, 17, 32);
        KeyPreview = true;

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 4,
            ColumnCount = 1
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 44));

        var lblIcon = new Label
        {
            Text = "🔒 EKRAN KİLİTLENDİ",
            Font = new Font("Segoe UI", 28f, FontStyle.Bold),
            ForeColor = Color.FromArgb(56, 189, 248),
            AutoSize = true,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 0, 0, 16)
        };

        _lblMessage = new Label
        {
            Text = "Öğretmeniniz anlatım yapıyor. Lütfen tahtaya bakın.",
            Font = new Font("Segoe UI", 16f),
            ForeColor = Color.FromArgb(226, 232, 240),
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.None
        };

        panel.Controls.Add(new Panel { Height = 1 }, 0, 0);
        panel.Controls.Add(lblIcon, 0, 1);
        panel.Controls.Add(_lblMessage, 0, 2);
        Controls.Add(panel);
    }

    public void UpdateMessage(string message)
    {
        if (!string.IsNullOrWhiteSpace(message))
            _lblMessage.Text = message;
        Bounds = SystemInformation.VirtualScreen;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Safety emergency local unlock: Ctrl+Alt+Shift+U
        if (e.Control && e.Alt && e.Shift && e.KeyCode == Keys.U)
        {
            Hide();
            return;
        }
        e.Handled = true;
        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }
}
