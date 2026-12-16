using System.Runtime.InteropServices;

namespace DualPad.Core.Input;

/// <summary>
/// Low-latency Windows mouse and keyboard synthesis via Win32 SendInput.
/// </summary>
public static class WindowsInputSender
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;

    private const uint MouseEventFMove = 0x0001;
    private const uint MouseEventFLeftDown = 0x0002;
    private const uint MouseEventFLeftUp = 0x0004;
    private const uint MouseEventFRightDown = 0x0008;
    private const uint MouseEventFRightUp = 0x0010;
    private const uint MouseEventFWheel = 0x0800;

    private const uint KeyEventFKeyUp = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT Mouse;
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
        [FieldOffset(0)] public HARDWAREINPUT Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint Msg;
        public ushort ParamL;
        public ushort ParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    public static void MoveMouseRelative(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        var inputs = new[]
        {
            new INPUT
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MOUSEINPUT { Dx = dx, Dy = dy, Flags = MouseEventFMove }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseWheel(int delta)
    {
        if (delta == 0) return;
        var inputs = new[]
        {
            new INPUT
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MOUSEINPUT { MouseData = unchecked((uint)delta), Flags = MouseEventFWheel }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseButton(bool rightButton, bool down)
    {
        uint flag = rightButton
            ? (down ? MouseEventFRightDown : MouseEventFRightUp)
            : (down ? MouseEventFLeftDown : MouseEventFLeftUp);

        var inputs = new[]
        {
            new INPUT
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MOUSEINPUT { Flags = flag }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseClick(bool rightButton)
    {
        uint down = rightButton ? MouseEventFRightDown : MouseEventFLeftDown;
        uint up = rightButton ? MouseEventFRightUp : MouseEventFLeftUp;
        var inputs = new[]
        {
            new INPUT { Type = InputMouse, Data = new InputUnion { Mouse = new MOUSEINPUT { Flags = down } } },
            new INPUT { Type = InputMouse, Data = new InputUnion { Mouse = new MOUSEINPUT { Flags = up } } }
        };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void KeyDown(ushort vk) => SendKey(vk, keyUp: false);
    public static void KeyUp(ushort vk) => SendKey(vk, keyUp: true);

    private static void SendKey(ushort vk, bool keyUp)
    {
        var inputs = new[]
        {
            new INPUT
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KEYBDINPUT { Vk = vk, Flags = keyUp ? KeyEventFKeyUp : 0u }
                }
            }
        };
        SendInput(1, inputs, Marshal.SizeOf<INPUT>());
    }

    public static ushort ParseVirtualKey(string token)
    {
        string key = token.Trim().ToUpperInvariant();
        if (key.Length == 1)
        {
            char c = key[0];
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                return c;
            }
        }

        return key switch
        {
            "CTRL" or "CONTROL" or "LCTRL" => 0x11,
            "ALT" or "MENU" => 0x12,
            "SHIFT" or "LSHIFT" => 0x10,
            "WIN" or "LWIN" => 0x5B,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "BACKSPACE" or "BS" => 0x08,
            "DELETE" or "DEL" => 0x2E,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            "F1" => 0x70,
            "F2" => 0x71,
            "F3" => 0x72,
            "F4" => 0x73,
            "F5" => 0x74,
            "F6" => 0x75,
            "F7" => 0x76,
            "F8" => 0x77,
            "F9" => 0x78,
            "F10" => 0x79,
            "F11" => 0x7A,
            "F12" => 0x7B,
            "PRINTSCREEN" or "PRTSC" => 0x2C,
            "VOLUP" => 0xAF,
            "VOLDOWN" => 0xAE,
            "MUTE" => 0xAD,
            "PLAYPAUSE" => 0xB3,
            _ => 0
        };
    }
}
