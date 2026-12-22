using System.Drawing;
using System.Windows.Forms;

namespace SinifYonetim.StudentAgent.UI;

public sealed class AnnouncementForm : Form
{
    public AnnouncementForm(string title, string message)
    {
        Text = string.IsNullOrWhiteSpace(title) ? "Öğretmen Duyurusu" : title;
        Size = new Size(460, 230);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(15, 23, 42);
        ForeColor = Color.FromArgb(241, 245, 249);
        Font = new Font("Segoe UI", 10f);

        var lblHeader = new Label
        {
            Text = "📢 " + Text,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.FromArgb(56, 189, 248),
            Location = new Point(20, 16),
            Size = new Size(405, 28)
        };

        var txtBody = new TextBox
        {
            Text = message,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(241, 245, 249),
            Font = new Font("Segoe UI", 10.5f),
            Location = new Point(20, 54),
            Size = new Size(405, 88),
            ScrollBars = ScrollBars.Vertical
        };

        var btnOk = new Button
        {
            Text = "Tamam",
            DialogResult = DialogResult.OK,
            Location = new Point(325, 152),
            Size = new Size(100, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(14, 165, 233),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        btnOk.FlatAppearance.BorderSize = 0;

        Controls.AddRange(new Control[] { lblHeader, txtBody, btnOk });
        AcceptButton = btnOk;
    }
}
