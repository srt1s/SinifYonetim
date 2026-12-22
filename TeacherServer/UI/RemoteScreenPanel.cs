using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SinifYonetim.Shared;

namespace SinifYonetim.TeacherServer.UI;

/// <summary>
/// Flicker-free high-FPS screen viewer with accurate aspect-ratio pointer & keyboard mapping.
/// </summary>
public sealed class RemoteScreenPanel : Control
{
    private Bitmap? _frame;
    private Rectangle _drawRect = Rectangle.Empty;
    private readonly Stopwatch _moveThrottle = Stopwatch.StartNew();

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool RemoteControlEnabled { get; set; }

    public event Action<InputEventPayload>? OnInputGenerated;

    public RemoteScreenPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.Selectable,
            true);
        BackColor = Color.FromArgb(2, 6, 23);
        TabStop = true;
    }

    public void SetFrame(byte[] jpegBytes)
    {
        try
        {
            using var ms = new MemoryStream(jpegBytes);
            using var img = Image.FromStream(ms);
            var bmp = new Bitmap(img);
            var old = _frame;
            _frame = bmp;
            old?.Dispose();
            Invalidate();
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);

        if (_frame is null)
        {
            using var brush = new SolidBrush(Theme.Muted);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            e.Graphics.DrawString("Canlı görüntü bekleniyor...", new Font("Segoe UI", 12f), brush, ClientRectangle, sf);
            _drawRect = Rectangle.Empty;
            return;
        }

        float scale = Math.Min((float)ClientSize.Width / _frame.Width, (float)ClientSize.Height / _frame.Height);
        int dw = Math.Max(1, (int)Math.Round(_frame.Width * scale));
        int dh = Math.Max(1, (int)Math.Round(_frame.Height * scale));
        int dx = (ClientSize.Width - dw) / 2;
        int dy = (ClientSize.Height - dh) / 2;
        _drawRect = new Rectangle(dx, dy, dw, dh);

        e.Graphics.InterpolationMode = InterpolationMode.Bilinear;
        e.Graphics.DrawImage(_frame, _drawRect);

        if (RemoteControlEnabled)
        {
            using var pen = new Pen(Theme.Success, 2f);
            e.Graphics.DrawRectangle(pen, _drawRect.X, _drawRect.Y, _drawRect.Width - 1, _drawRect.Height - 1);
        }
    }

    private bool TryNormalizePoint(Point pt, out double nx, out double ny)
    {
        nx = 0;
        ny = 0;
        if (_drawRect.Width <= 0 || _drawRect.Height <= 0)
            return false;
        nx = (pt.X - _drawRect.X) / (double)_drawRect.Width;
        ny = (pt.Y - _drawRect.Y) / (double)_drawRect.Height;
        return nx is >= 0.0 and <= 1.0 && ny is >= 0.0 and <= 1.0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!RemoteControlEnabled) return;
        if (_moveThrottle.ElapsedMilliseconds < 33) return;
        if (!TryNormalizePoint(e.Location, out var nx, out var ny)) return;
        _moveThrottle.Restart();
        OnInputGenerated?.Invoke(new InputEventPayload { Kind = "mouse_move", X = nx, Y = ny });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (!RemoteControlEnabled) return;
        if (!TryNormalizePoint(e.Location, out var nx, out var ny)) return;
        OnInputGenerated?.Invoke(new InputEventPayload
        {
            Kind = "mouse_down",
            X = nx,
            Y = ny,
            Button = MapButton(e.Button)
        });
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!RemoteControlEnabled) return;
        if (!TryNormalizePoint(e.Location, out var nx, out var ny)) return;
        OnInputGenerated?.Invoke(new InputEventPayload
        {
            Kind = "mouse_up",
            X = nx,
            Y = ny,
            Button = MapButton(e.Button)
        });
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!RemoteControlEnabled) return;
        if (!TryNormalizePoint(e.Location, out var nx, out var ny)) return;
        OnInputGenerated?.Invoke(new InputEventPayload
        {
            Kind = "mouse_wheel",
            X = nx,
            Y = ny,
            Delta = e.Delta
        });
    }

    protected override bool IsInputKey(Keys keyData)
    {
        // Capture arrows, Tab, Escape, Enter directly when focused in remote control mode
        return RemoteControlEnabled || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!RemoteControlEnabled)
        {
            base.OnKeyDown(e);
            return;
        }

        if (TryMapWinFormsKeyToCode(e.KeyCode, out var code))
        {
            e.Handled = true;
            OnInputGenerated?.Invoke(new InputEventPayload { Kind = "key_down", Code = code });
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (!RemoteControlEnabled)
        {
            base.OnKeyUp(e);
            return;
        }

        if (TryMapWinFormsKeyToCode(e.KeyCode, out var code))
        {
            e.Handled = true;
            OnInputGenerated?.Invoke(new InputEventPayload { Kind = "key_up", Code = code });
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!RemoteControlEnabled)
        {
            base.OnKeyPress(e);
            return;
        }

        // Send Turkish / non-ASCII printable characters directly via Unicode text_input
        if (e.KeyChar > 127 && !char.IsControl(e.KeyChar))
        {
            e.Handled = true;
            OnInputGenerated?.Invoke(new InputEventPayload { Kind = "text_input", Text = e.KeyChar.ToString() });
        }
    }

    private static int MapButton(MouseButtons b) => b switch
    {
        MouseButtons.Middle => 1,
        MouseButtons.Right => 2,
        _ => 0
    };

    private static bool TryMapWinFormsKeyToCode(Keys key, out string code)
    {
        if (key is >= Keys.A and <= Keys.Z)
        {
            code = "Key" + key;
            return true;
        }
        if (key is >= Keys.D0 and <= Keys.D9)
        {
            code = "Digit" + (key - Keys.D0);
            return true;
        }
        if (key is >= Keys.F1 and <= Keys.F12)
        {
            code = key.ToString();
            return true;
        }

        code = key switch
        {
            Keys.Back => "Backspace",
            Keys.Tab => "Tab",
            Keys.Return => "Enter",
            Keys.ShiftKey or Keys.LShiftKey => "ShiftLeft",
            Keys.RShiftKey => "ShiftRight",
            Keys.ControlKey or Keys.LControlKey => "ControlLeft",
            Keys.RControlKey => "ControlRight",
            Keys.Menu or Keys.LMenu => "AltLeft",
            Keys.RMenu => "AltRight",
            Keys.Capital => "CapsLock",
            Keys.Escape => "Escape",
            Keys.Space => "Space",
            Keys.PageUp => "PageUp",
            Keys.PageDown => "PageDown",
            Keys.End => "End",
            Keys.Home => "Home",
            Keys.Left => "ArrowLeft",
            Keys.Up => "ArrowUp",
            Keys.Right => "ArrowRight",
            Keys.Down => "ArrowDown",
            Keys.Insert => "Insert",
            Keys.Delete => "Delete",
            Keys.LWin => "MetaLeft",
            Keys.RWin => "MetaRight",
            Keys.OemMinus => "Minus",
            Keys.Oemplus => "Equal",
            Keys.Oemcomma => "Comma",
            Keys.OemPeriod => "Period",
            Keys.OemQuestion => "Slash",
            Keys.OemSemicolon => "Semicolon",
            Keys.OemQuotes => "Quote",
            Keys.OemOpenBrackets => "BracketLeft",
            Keys.OemCloseBrackets => "BracketRight",
            Keys.OemPipe => "Backslash",
            Keys.Oemtilde => "Backquote",
            _ => string.Empty
        };
        return !string.IsNullOrEmpty(code);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _frame?.Dispose();
            _frame = null;
        }
        base.Dispose(disposing);
    }
}
