using System.Runtime.InteropServices;
using SinifYonetim.Shared;

namespace SinifYonetim.StudentAgent.Services;

public sealed class InputControlService
{
    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;

    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private readonly bool _dryRun;
    public int ProcessedEventsCount { get; private set; }

    public InputControlService(bool dryRun = false)
    {
        _dryRun = dryRun;
    }

    public void HandleInput(InputEventPayload ev)
    {
        ProcessedEventsCount++;
        if (_dryRun)
            return;

        try
        {
            switch (ev.Kind)
            {
                case "mouse_move":
                    SendMouse(ev.X, ev.Y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE, 0);
                    break;

                case "mouse_down":
                    SendMouse(ev.X, ev.Y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MapMouseButton(ev.Button, true), 0);
                    break;

                case "mouse_up":
                    SendMouse(ev.X, ev.Y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MapMouseButton(ev.Button, false), 0);
                    break;

                case "mouse_wheel":
                    SendMouse(ev.X, ev.Y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_WHEEL, unchecked((uint)ev.Delta));
                    break;

                case "key_down":
                    HandleKey(ev.Code, ev.Key, isUp: false);
                    break;

                case "key_up":
                    HandleKey(ev.Code, ev.Key, isUp: true);
                    break;

                case "text_input":
                    if (!string.IsNullOrEmpty(ev.Text))
                        SendUnicodeText(ev.Text);
                    break;

                case "shortcut":
                    HandleShortcut(ev.Text);
                    break;
            }
        }
        catch
        {
            // Ignore OS input injection failures (e.g., elevated UAC desktop)
        }
    }

    private static uint MapMouseButton(int button, bool down) => button switch
    {
        1 => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
        2 => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
        _ => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP
    };

    private static void SendMouse(double normX, double normY, uint flags, uint mouseData)
    {
        int absX = (int)Math.Clamp(Math.Round(normX * 65535.0), 0, 65535);
        int absY = (int)Math.Clamp(Math.Round(normY * 65535.0), 0, 65535);

        var inputs = new[]
        {
            new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion
                {
                    mi = new MOUSEINPUT
                    {
                        dx = absX,
                        dy = absY,
                        mouseData = mouseData,
                        dwFlags = flags
                    }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void HandleKey(string? code, string? key, bool isUp)
    {
        // For printable non-ASCII Turkish characters (ğ, ü, ş, ı, İ, ö, ç), send Unicode directly on key_down
        if (!string.IsNullOrEmpty(key) && key.Length == 1 && key[0] > 127)
        {
            if (!isUp)
                SendUnicodeText(key);
            return;
        }

        if (TryMapCodeToVk(code, key, out var vk, out var extended))
        {
            SendVk(vk, isUp, extended);
        }
    }

    private static void HandleShortcut(string? name)
    {
        switch (name?.ToLowerInvariant())
        {
            case "alt_tab":
                SendVk(0x12, false, false); // Alt
                SendVk(0x09, false, false); // Tab
                SendVk(0x09, true, false);
                SendVk(0x12, true, false);
                break;

            case "win_d":
                SendVk(0x5B, false, true);  // LWin
                SendVk(0x44, false, false); // D
                SendVk(0x44, true, false);
                SendVk(0x5B, true, true);
                break;

            case "alt_f4":
                SendVk(0x12, false, false); // Alt
                SendVk(0x73, false, false); // F4
                SendVk(0x73, true, false);
                SendVk(0x12, true, false);
                break;

            case "esc":
                SendVk(0x1B, false, false);
                SendVk(0x1B, true, false);
                break;
        }
    }

    private static void SendVk(ushort vk, bool isUp, bool extended)
    {
        uint flags = (isUp ? KEYEVENTF_KEYUP : 0) | (extended ? KEYEVENTF_EXTENDEDKEY : 0);
        var inputs = new[]
        {
            new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT { wVk = vk, dwFlags = flags }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendUnicodeText(string text)
    {
        var list = new List<INPUT>(text.Length * 2);
        foreach (char ch in text)
        {
            list.Add(new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE }
                }
            });
            list.Add(new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP }
                }
            });
        }
        if (list.Count > 0)
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf<INPUT>());
    }

    public static bool TryMapCodeToVk(string? code, string? key, out ushort vk, out bool extended)
    {
        vk = 0;
        extended = false;

        if (!string.IsNullOrEmpty(code))
        {
            if (code.Length == 4 && code.StartsWith("Key", StringComparison.Ordinal) && code[3] is >= 'A' and <= 'Z')
            {
                vk = code[3];
                return true;
            }
            if (code.Length == 6 && code.StartsWith("Digit", StringComparison.Ordinal) && code[5] is >= '0' and <= '9')
            {
                vk = code[5];
                return true;
            }
            if (code.StartsWith("F", StringComparison.Ordinal) && int.TryParse(code[1..], out var fn) && fn is >= 1 and <= 12)
            {
                vk = (ushort)(0x6F + fn);
                return true;
            }

            switch (code)
            {
                case "Backspace": vk = 0x08; return true;
                case "Tab": vk = 0x09; return true;
                case "Enter":
                case "NumpadEnter": vk = 0x0D; return true;
                case "ShiftLeft": vk = 0xA0; return true;
                case "ShiftRight": vk = 0xA1; return true;
                case "ControlLeft": vk = 0xA2; return true;
                case "ControlRight": vk = 0xA3; extended = true; return true;
                case "AltLeft": vk = 0xA4; return true;
                case "AltRight": vk = 0xA5; extended = true; return true;
                case "CapsLock": vk = 0x14; return true;
                case "Escape": vk = 0x1B; return true;
                case "Space": vk = 0x20; return true;
                case "PageUp": vk = 0x21; extended = true; return true;
                case "PageDown": vk = 0x22; extended = true; return true;
                case "End": vk = 0x23; extended = true; return true;
                case "Home": vk = 0x24; extended = true; return true;
                case "ArrowLeft": vk = 0x25; extended = true; return true;
                case "ArrowUp": vk = 0x26; extended = true; return true;
                case "ArrowRight": vk = 0x27; extended = true; return true;
                case "ArrowDown": vk = 0x28; extended = true; return true;
                case "Insert": vk = 0x2D; extended = true; return true;
                case "Delete": vk = 0x2E; extended = true; return true;
                case "MetaLeft": vk = 0x5B; extended = true; return true;
                case "MetaRight": vk = 0x5C; extended = true; return true;
                case "Minus": vk = 0xBD; return true;
                case "Equal": vk = 0xBB; return true;
                case "BracketLeft": vk = 0xDB; return true;
                case "BracketRight": vk = 0xDD; return true;
                case "Backslash": vk = 0xDC; return true;
                case "Semicolon": vk = 0xBA; return true;
                case "Quote": vk = 0xDE; return true;
                case "Comma": vk = 0xBC; return true;
                case "Period": vk = 0xBE; return true;
                case "Slash": vk = 0xBF; return true;
                case "Backquote": vk = 0xC0; return true;
            }
        }

        if (!string.IsNullOrEmpty(key) && key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = c;
                return true;
            }
        }

        return false;
    }
}
