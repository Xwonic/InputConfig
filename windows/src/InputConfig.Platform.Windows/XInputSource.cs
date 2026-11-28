using System.Runtime.InteropServices;
using InputConfig.Core.Engine;

namespace InputConfig.Platform.Windows;

/// <summary>Xbox 360/One/Series controllers, and anything that presents as XInput (Steam Input, DS4Windows, 8BitDo in X mode).
/// Slots follow the XInput user index, 0 to 3.</summary>
public sealed class XInputSource : IControllerSource
{
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD { public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE { public uint dwPacketNumber; public XINPUT_GAMEPAD Gamepad; }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_VIBRATION { public ushort wLeftMotorSpeed, wRightMotorSpeed; }

    // Ordinal 100 is XInputGetStateEx, the undocumented variant that also reports the Guide button.
    [DllImport("xinput1_4.dll", EntryPoint = "#100")] private static extern uint GetStateEx(uint index, out XINPUT_STATE state);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] private static extern uint GetState(uint index, out XINPUT_STATE state);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] private static extern uint SetState(uint index, ref XINPUT_VIBRATION v);

    private bool _useEx = true;
    private readonly ControllerState[] _states = { new(), new(), new(), new() };
    private readonly bool[] _connected = new bool[4];
    private readonly long[] _nextProbe = new long[4];
    private readonly long[] _rumbleUntil = new long[4];

    public int SlotCount => 4;
    public string? DeviceName(int slot) => _connected[slot] ? $"XInput controller {slot + 1}" : null;

    public ControllerState? Read(int slot)
    {
        if (slot < 0 || slot >= 4) return null;
        long now = Environment.TickCount64;
        // A slot with nothing in it is slow to query, so a disconnected one is only probed once a second.
        if (!_connected[slot] && now < _nextProbe[slot]) return null;
        uint rc;
        XINPUT_STATE s;
        try { rc = _useEx ? GetStateEx((uint)slot, out s) : GetState((uint)slot, out s); }
        catch (EntryPointNotFoundException) { _useEx = false; rc = GetState((uint)slot, out s); }
        catch (DllNotFoundException) { return null; }
        if (rc != 0) { _connected[slot] = false; _nextProbe[slot] = now + 1000; return null; }
        _connected[slot] = true;

        if (_rumbleUntil[slot] != 0 && now >= _rumbleUntil[slot]) { _rumbleUntil[slot] = 0; var z = new XINPUT_VIBRATION(); SetState((uint)slot, ref z); }

        var st = _states[slot]; var g = s.Gamepad; ushort b = g.wButtons;
        st.Buttons[0] = (b & 0x1000) != 0 ? 1 : 0;   // A
        st.Buttons[1] = (b & 0x2000) != 0 ? 1 : 0;   // B
        st.Buttons[2] = (b & 0x4000) != 0 ? 1 : 0;   // X
        st.Buttons[3] = (b & 0x8000) != 0 ? 1 : 0;   // Y
        st.Buttons[4] = (b & 0x0100) != 0 ? 1 : 0;   // LB
        st.Buttons[5] = (b & 0x0200) != 0 ? 1 : 0;   // RB
        st.Buttons[6] = g.bLeftTrigger / 255f;
        st.Buttons[7] = g.bRightTrigger / 255f;
        st.Buttons[8] = (b & 0x0020) != 0 ? 1 : 0;   // Back / View
        st.Buttons[9] = (b & 0x0010) != 0 ? 1 : 0;   // Start / Menu
        st.Buttons[10] = (b & 0x0400) != 0 ? 1 : 0;  // Guide
        st.Buttons[11] = (b & 0x0040) != 0 ? 1 : 0;  // L3
        st.Buttons[12] = (b & 0x0080) != 0 ? 1 : 0;  // R3
        st.Axes[0] = Norm(g.sThumbLX);
        st.Axes[1] = -Norm(g.sThumbLY);              // down is positive, as in the Mac app
        st.Axes[2] = Norm(g.sThumbRX);
        st.Axes[3] = -Norm(g.sThumbRY);
        st.Axes[4] = g.bLeftTrigger / 255f;
        st.Axes[5] = g.bRightTrigger / 255f;
        st.HatX[0] = ((b & 0x0008) != 0 ? 1 : 0) - ((b & 0x0004) != 0 ? 1 : 0);
        st.HatY[0] = ((b & 0x0001) != 0 ? 1 : 0) - ((b & 0x0002) != 0 ? 1 : 0);
        return st;
    }

    private static float Norm(short v) => Math.Clamp(v / 32767f, -1f, 1f);

    public void Rumble(int slot, float intensity, int durationMs)
    {
        if (slot < 0 || slot >= 4 || !_connected[slot]) return;
        ushort speed = (ushort)(Math.Clamp(intensity, 0, 1) * 65535);
        var v = new XINPUT_VIBRATION { wLeftMotorSpeed = speed, wRightMotorSpeed = speed };
        try { SetState((uint)slot, ref v); _rumbleUntil[slot] = Environment.TickCount64 + Math.Max(30, durationMs); } catch { }
    }
}
