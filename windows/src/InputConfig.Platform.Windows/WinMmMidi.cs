using System.Runtime.InteropServices;
using System.Text;
using InputConfig.Core.Engine;

namespace InputConfig.Platform.Windows;

/// <summary>MIDI in and out through the classic winmm API (works on every Windows version, no extra packages).
/// Windows has no built-in virtual MIDI port, so to reach a DAW install a loopback driver such as loopMIDI and pick it as the output.</summary>
public static class WinMm
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MIDIINCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwSupport; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MIDIOUTCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public ushort wTechnology, wVoices, wNotes, wChannelMask; public uint dwSupport; }

    public delegate void MidiInProc(IntPtr hMidiIn, uint msg, IntPtr instance, IntPtr p1, IntPtr p2);

    [DllImport("winmm.dll")] public static extern uint midiInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint midiInGetDevCaps(UIntPtr id, ref MIDIINCAPS caps, uint size);
    [DllImport("winmm.dll")] public static extern uint midiInOpen(out IntPtr h, uint id, MidiInProc cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] public static extern uint midiInStart(IntPtr h);
    [DllImport("winmm.dll")] public static extern uint midiInStop(IntPtr h);
    [DllImport("winmm.dll")] public static extern uint midiInClose(IntPtr h);
    [DllImport("winmm.dll")] public static extern uint midiOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint midiOutGetDevCaps(UIntPtr id, ref MIDIOUTCAPS caps, uint size);
    [DllImport("winmm.dll")] public static extern uint midiOutOpen(out IntPtr h, uint id, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] public static extern uint midiOutShortMsg(IntPtr h, uint msg);
    [DllImport("winmm.dll")] public static extern uint midiOutClose(IntPtr h);

    public const uint CALLBACK_FUNCTION = 0x30000, MIM_DATA = 0x3C3;

    public static List<string> InputNames()
    {
        var l = new List<string>();
        try
        {
            for (uint i = 0; i < midiInGetNumDevs(); i++) { var c = new MIDIINCAPS(); midiInGetDevCaps((UIntPtr)i, ref c, (uint)Marshal.SizeOf<MIDIINCAPS>()); l.Add(c.szPname); }
        }
        catch (DllNotFoundException) { }
        return l;
    }

    public static List<string> OutputNames()
    {
        var l = new List<string>();
        try
        {
            for (uint i = 0; i < midiOutGetNumDevs(); i++) { var c = new MIDIOUTCAPS(); midiOutGetDevCaps((UIntPtr)i, ref c, (uint)Marshal.SizeOf<MIDIOUTCAPS>()); l.Add(c.szPname); }
        }
        catch (DllNotFoundException) { }
        return l;
    }
}

/// <summary>Listens to every MIDI input device and hands each short message to the engine.</summary>
public sealed class MidiInputListener : IDisposable
{
    private readonly List<IntPtr> _handles = new();
    private readonly WinMm.MidiInProc _proc;   // kept in a field so the delegate is not collected while winmm holds it
    private readonly Action<MidiMessage> _onMessage;

    public MidiInputListener(Action<MidiMessage> onMessage)
    {
        _onMessage = onMessage;
        _proc = Callback;
    }

    public int Open()
    {
        try
        {
            for (uint i = 0; i < WinMm.midiInGetNumDevs(); i++)
                if (WinMm.midiInOpen(out var h, i, _proc, IntPtr.Zero, WinMm.CALLBACK_FUNCTION) == 0) { WinMm.midiInStart(h); _handles.Add(h); }
        }
        catch (DllNotFoundException) { }
        return _handles.Count;
    }

    private void Callback(IntPtr h, uint msg, IntPtr inst, IntPtr p1, IntPtr p2)
    {
        if (msg != WinMm.MIM_DATA) return;
        uint v = (uint)p1.ToInt64();
        var status = (byte)(v & 0xFF);
        if (status == 0xFE || status == 0xF8) return;          // active sensing and clock are noise here
        _onMessage(new MidiMessage(status, (byte)((v >> 8) & 0x7F), (byte)((v >> 16) & 0x7F)));
    }

    public void Dispose()
    {
        foreach (var h in _handles) { try { WinMm.midiInStop(h); WinMm.midiInClose(h); } catch { } }
        _handles.Clear();
    }
}

/// <summary>An output sink that sends keyboard, mouse and system output through <see cref="SendInputSink"/> and MIDI to one output device.</summary>
public sealed class WindowsOutputSink : IOutputSink, IDisposable
{
    private readonly SendInputSink _inner = new();
    private IntPtr _midiOut;

    public void OpenMidiOutput(int deviceIndex)
    {
        CloseMidi();
        try { if (WinMm.midiOutOpen(out _midiOut, (uint)deviceIndex, IntPtr.Zero, IntPtr.Zero, 0) != 0) _midiOut = IntPtr.Zero; }
        catch (DllNotFoundException) { _midiOut = IntPtr.Zero; }
    }

    private void CloseMidi() { if (_midiOut != IntPtr.Zero) { WinMm.midiOutClose(_midiOut); _midiOut = IntPtr.Zero; } }

    public void Key(int vk, bool down) => _inner.Key(vk, down);
    public void MouseButton(int b, bool down) => _inner.MouseButton(b, down);
    public void MouseMove(int dx, int dy) => _inner.MouseMove(dx, dy);
    public void MouseMoveTo(int x, int y) => _inner.MouseMoveTo(x, y);
    public void CenterPointer() => _inner.CenterPointer();
    public void Wheel(int v, int h) => _inner.Wheel(v, h);
    public void TypeText(string t) => _inner.TypeText(t);
    public bool SystemAction(Core.Models.SystemActionKind k, string? p) => _inner.SystemAction(k, p);

    public void Midi(MidiMessage m)
    {
        if (_midiOut == IntPtr.Zero) return;
        WinMm.midiOutShortMsg(_midiOut, m.Status | ((uint)m.Data1 << 8) | ((uint)m.Data2 << 16));
    }

    public void Dispose() => CloseMidi();
}
