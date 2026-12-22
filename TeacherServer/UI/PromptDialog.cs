using System.Drawing;
using System.Windows.Forms;

namespace SinifYonetim.TeacherServer.UI;

public sealed class PromptDialog : Form
{
    private readonly TextBox _txtInput;
    public string InputValue => _txtInput.Text;

    public PromptDialog(string title, string promptLabel, string defaultValue = "", string confirmText = "Gönder")
    {
        Text = title;
        Size = new Size(460, 195);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);

        var lbl = new Label
        {
            Text = promptLabel,
            ForeColor = Theme.Muted,
            Location = new Point(20, 18),
            Size = new Size(405, 24)
        };

        _txtInput = new TextBox
        {
            Text = defaultValue,
            Location = new Point(20, 48),
            Size = new Size(405, 28),
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10f)
        };

        var btnCancel = Theme.MakeButton("İptal", Theme.Surface2, 95, 34);
        btnCancel.Location = new Point(220, 100);
        btnCancel.DialogResult = DialogResult.Cancel;

        var btnOk = Theme.MakeButton(confirmText, Theme.Primary, 100, 34);
        btnOk.Location = new Point(325, 100);
        btnOk.DialogResult = DialogResult.OK;

        Controls.AddRange(new Control[] { lbl, _txtInput, btnCancel, btnOk });
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }
}
