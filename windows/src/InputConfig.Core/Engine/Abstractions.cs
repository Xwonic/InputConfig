using InputConfig.Core.Models;

namespace InputConfig.Core.Engine;

/// <summary>One controller's state, in the index convention presets use (the same as the Mac app):
/// buttons 0 A/Cross, 1 B/Circle, 2 X/Square, 3 Y/Triangle, 4 LB, 5 RB, 6 LT, 7 RT, 8 View, 9 Menu, 10 Guide, 11 L3, 12 R3;
/// axes 0 LX, 1 LY (down is positive), 2 RX, 3 RY, 4 LT, 5 RT; hat 0 is the D-pad (y up is positive).</summary>
public sealed class ControllerState
{
    public readonly float[] Buttons = new float[32];
    public readonly float[] Axes = new float[16];
    public readonly float[] HatX = new float[4];
    public readonly float[] HatY = new float[4];
}

public interface IControllerSource
{
    int SlotCount { get; }
    /// <summary>null when nothing is connected in that slot.</summary>
    ControllerState? Read(int slot);
    string? DeviceName(int slot);
    void Rumble(int slot, float intensity, int durationMs);
}

public readonly record struct MidiMessage(byte Status, byte Data1, byte Data2);

public interface IOutputSink
{
    /// <summary>A Windows virtual-key code going down or up.</summary>
    void Key(int vk, bool down);
    /// <summary>0 left, 1 right, 2 middle, 3 back (X1), 4 forward (X2).</summary>
    void MouseButton(int button, bool down);
    void MouseMove(int dx, int dy);
    void MouseMoveTo(int x, int y);
    void CenterPointer();
    /// <summary>Wheel units, 120 per notch. Positive vertical is up, positive horizontal is right.</summary>
    void Wheel(int vertical, int horizontal);
    void TypeText(string text);
    /// <returns>false when this system function has no Windows equivalent.</returns>
    bool SystemAction(SystemActionKind kind, string? parameter);
    void Midi(MidiMessage message);
}

public sealed class EngineSettings
{
    /// <summary>Mac Command shortcuts become Ctrl shortcuts. False sends the Windows key instead.</summary>
    public bool CommandIsControl { get; set; } = true;
    public double PointerSpeed { get; set; } = 1.0;
    public double ScrollSpeed { get; set; } = 1.0;
}

public sealed class AppActionEventArgs : EventArgs
{
    public AppActionKind Kind { get; init; }
    public Guid? TargetPresetID { get; init; }
}
