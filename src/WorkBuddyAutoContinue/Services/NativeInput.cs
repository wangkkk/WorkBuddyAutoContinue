using System.Runtime.InteropServices;
using System.Text;

namespace WorkBuddyAutoContinue.Services;

internal static class NativeInput
{
    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;
    private const ushort VkControl = 0x11;
    private const ushort VkReturn = 0x0D;
    private const ushort VkV = 0x56;
    private const ushort VkA = 0x41;
    private const ushort VkBack = 0x08;
    private const uint MouseEventFLeftDown = 0x0002;
    private const uint MouseEventFLeftUp = 0x0004;
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    public static void SendCtrlV() => SendChord(VkControl, VkV);

    public static void SendCtrlA() => SendChord(VkControl, VkA);

    public static void SendBackspace() => SendKey(VkBack);

    public static void SendEnter() => SendKey(VkReturn);

    public static void SendCtrlEnter() => SendChord(VkControl, VkReturn);

    public static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(40);
        mouse_event(MouseEventFLeftDown, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(30);
        mouse_event(MouseEventFLeftUp, 0, 0, 0, UIntPtr.Zero);
    }

    public static ClipboardSnapshot CaptureClipboard()
    {
        if (!TryOpenClipboard())
        {
            return default;
        }

        try
        {
            if (!IsClipboardFormatAvailable(CfUnicodeText))
            {
                return default;
            }

            var handle = GetClipboardData(CfUnicodeText);
            if (handle == IntPtr.Zero)
            {
                return default;
            }

            var pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                return default;
            }

            try
            {
                return new ClipboardSnapshot(Marshal.PtrToStringUni(pointer), true);
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static bool SetClipboardText(string text)
    {
        if (!TryOpenClipboard())
        {
            return false;
        }

        try
        {
            EmptyClipboard();
            var bytes = Encoding.Unicode.GetBytes(text + "\0");
            var handle = GlobalAlloc(GmemMoveable, (UIntPtr)bytes.Length);
            if (handle == IntPtr.Zero)
            {
                return false;
            }

            var pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                GlobalFree(handle);
                return false;
            }

            try
            {
                Marshal.Copy(bytes, 0, pointer, bytes.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }

            if (SetClipboardData(CfUnicodeText, handle) == IntPtr.Zero)
            {
                GlobalFree(handle);
                return false;
            }

            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static void ClearClipboard()
    {
        if (!TryOpenClipboard())
        {
            return;
        }

        try
        {
            EmptyClipboard();
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static void RestoreClipboard(ClipboardSnapshot snapshot)
    {
        if (snapshot.HadText && snapshot.Text is not null)
        {
            SetClipboardText(snapshot.Text);
        }
        else
        {
            ClearClipboard();
        }
    }

    private static void SendChord(ushort modifier, ushort key)
    {
        var inputs = new[]
        {
            CreateKeyInput(modifier, 0),
            CreateKeyInput(key, 0),
            CreateKeyInput(key, KeyEventFKeyUp),
            CreateKeyInput(modifier, KeyEventFKeyUp),
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static void SendKey(ushort key)
    {
        var inputs = new[]
        {
            CreateKeyInput(key, 0),
            CreateKeyInput(key, KeyEventFKeyUp),
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static Input CreateKeyInput(ushort virtualKey, uint flags) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion
        {
            Keyboard = new KeyboardInput
            {
                VirtualKey = virtualKey,
                ScanCode = (ushort)MapVirtualKeyW(virtualKey, 0),
                Flags = flags,
            },
        },
    };

    private static bool TryOpenClipboard()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return true;
            }

            Thread.Sleep(25);
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint inputCount, Input[] inputs, int inputSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern IntPtr SetClipboardData(uint format, IntPtr memoryHandle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr memoryHandle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memoryHandle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr memoryHandle);
}

internal readonly record struct ClipboardSnapshot(string? Text, bool HadText);
