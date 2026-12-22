using System.Drawing;
using System.Windows.Forms;

namespace SinifYonetim.TeacherServer.UI;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(11, 17, 32);
    public static readonly Color Surface = Color.FromArgb(17, 28, 51);
    public static readonly Color Surface2 = Color.FromArgb(26, 39, 68);
    public static readonly Color Border = Color.FromArgb(42, 58, 92);
    public static readonly Color Text = Color.FromArgb(241, 245, 249);
    public static readonly Color Muted = Color.FromArgb(148, 163, 184);
    public static readonly Color Primary = Color.FromArgb(14, 165, 233);
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);
    public static readonly Color DangerBg = Color.FromArgb(65, 22, 32);
    public static readonly Color Warn = Color.FromArgb(217, 119, 6);
    public static readonly Color Success = Color.FromArgb(22, 163, 74);
    public static readonly Color PinYellow = Color.FromArgb(250, 204, 21);

    public static Button MakeButton(string text, Color backColor, int width = 0, int height = 32, Font? font = null)
    {
        var btn = new Button
        {
            Text = text,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Height = height,
            AutoSize = width == 0,
            Cursor = Cursors.Hand,
            Font = font ?? new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(8, 0, 8, 0)
        };
        if (width > 0) btn.Width = width;
        btn.FlatAppearance.BorderColor = backColor == Surface2 ? Border : backColor;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    public static TextBox MakeTextBox(string placeholder = "", int width = 200)
    {
        return new TextBox
        {
            Width = width,
            BackColor = Bg,
            ForeColor = Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5f),
            PlaceholderText = placeholder
        };
    }

    public static bool TryNormalizeHttpUrl(string raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        var candidate = raw.Trim();
        if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            candidate = "https://" + candidate;
        }
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            normalized = uri.ToString();
            return true;
        }
        return false;
    }
}
