using System.Diagnostics;
using System.Runtime.InteropServices;
using InputConfig.Core.Engine;
using InputConfig.Core.Models;

namespace InputConfig.Platform.Windows;

/// <summary>Keyboard, mouse and system output through SendInput. Keys go out as scan codes, which is what games
/// reading DirectInput or Raw Input respond to; mouse motion is relative, which is what games reading Raw Input respond to.</summary>
public sealed class SendInputSink : IOutputSink
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL, wParamH; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();

    private const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4, KEYEVENTF_SCANCODE = 8;
    private const uint MOUSEEVENTF_MOVE = 1, MOUSEEVENTF_LEFTDOWN = 2, MOUSEEVENTF_LEFTUP = 4, MOUSEEVENTF_RIGHTDOWN = 8,
        MOUSEEVENTF_RIGHTUP = 0x10, MOUSEEVENTF_MIDDLEDOWN = 0x20, MOUSEEVENTF_MIDDLEUP = 0x40, MOUSEEVENTF_XDOWN = 0x80,
        MOUSEEVENTF_XUP = 0x100, MOUSEEVENTF_WHEEL = 0x800, MOUSEEVENTF_HWHEEL = 0x1000;

    private static void Send(params INPUT[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    private static INPUT Kbd(ushort vk, ushort scan, uint flags) =>
        new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } };

    private static INPUT Mouse(int dx, int dy, uint data, uint flags) =>
        new() { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags } } };

    public void Key(int vk, bool down)
    {
        ushort scan = (ushort)MapVirtualKey((uint)vk, 0 /* MAPVK_VK_TO_VSC */);
        uint flags = (down ? 0u : KEYEVENTF_KEYUP) | (KeyMap.IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0);
        // Media and browser keys have no scan code and go by virtual key.
        if (scan != 0) Send(Kbd(0, scan, flags | KEYEVENTF_SCANCODE));
        else Send(Kbd((ushort)vk, 0, flags));
    }

    public void MouseButton(int button, bool down)
    {
        switch (button)
        {
            case 0: Send(Mouse(0, 0, 0, down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP)); break;
            case 1: Send(Mouse(0, 0, 0, down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP)); break;
            case 2: Send(Mouse(0, 0, 0, down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP)); break;
            case 3: Send(Mouse(0, 0, 1, down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP)); break;
            case 4: Send(Mouse(0, 0, 2, down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP)); break;
        }
    }

    public void MouseMove(int dx, int dy) => Send(Mouse(dx, dy, 0, MOUSEEVENTF_MOVE));
    public void MouseMoveTo(int x, int y) => SetCursorPos(x, y);
    public void CenterPointer() => SetCursorPos(GetSystemMetrics(0) / 2, GetSystemMetrics(1) / 2);

    public void Wheel(int vertical, int horizontal)
    {
        if (vertical != 0) Send(Mouse(0, 0, unchecked((uint)vertical), MOUSEEVENTF_WHEEL));
        if (horizontal != 0) Send(Mouse(0, 0, unchecked((uint)horizontal), MOUSEEVENTF_HWHEEL));
    }

    public void TypeText(string text)
    {
        var list = new List<INPUT>();
        foreach (char c in text)
        {
            list.Add(Kbd(0, c, KEYEVENTF_UNICODE));
            list.Add(Kbd(0, c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
        }
        if (list.Count > 0) Send(list.ToArray());
    }

    private void Tap(int vk) { Key(vk, true); Key(vk, false); }
    private void Chord(params int[] vks) { foreach (var v in vks) Key(v, true); foreach (var v in vks.Reverse()) Key(v, false); }

    public bool SystemAction(SystemActionKind kind, string? parameter)
    {
        switch (kind)
        {
            case SystemActionKind.VolumeUp: Tap(0xAF); return true;
            case SystemActionKind.VolumeDown: Tap(0xAE); return true;
            case SystemActionKind.MuteToggle: Tap(0xAD); return true;
            case SystemActionKind.PlayPause: Tap(0xB3); return true;
            case SystemActionKind.NextTrack: Tap(0xB0); return true;
            case SystemActionKind.PreviousTrack: Tap(0xB1); return true;
            case SystemActionKind.MissionControl: Chord(KeyMap.VK_LWIN, 0x09); return true;          // Win+Tab: Task View
            case SystemActionKind.Spotlight: Chord(KeyMap.VK_LWIN, 0x53); return true;               // Win+S: Search
            case SystemActionKind.Launchpad: Tap(KeyMap.VK_LWIN); return true;                        // Start menu
            case SystemActionKind.ScreenshotMenu: Chord(KeyMap.VK_LWIN, KeyMap.VK_LSHIFT, 0x53); return true; // Win+Shift+S
            case SystemActionKind.StartDictation: Chord(KeyMap.VK_LWIN, 0x48); return true;          // Win+H: voice typing
            case SystemActionKind.ZoomIn: Chord(KeyMap.VK_LWIN, 0xBB); return true;                  // Win+Plus: Magnifier
            case SystemActionKind.ZoomOut: Chord(KeyMap.VK_LWIN, 0xBD); return true;
            case SystemActionKind.LockScreen: return LockWorkStation();
            case SystemActionKind.OpenURL:
            case SystemActionKind.OpenApp:
                if (string.IsNullOrWhiteSpace(parameter)) return false;
                try { Process.Start(new ProcessStartInfo(parameter) { UseShellExecute = true }); return true; } catch { return false; }
            default: return false;
        }
    }

    // MIDI output is handled by WinMmMidiOut, which wraps this sink.
    public void Midi(MidiMessage message) { }
}
