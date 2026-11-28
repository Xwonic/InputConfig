using System.Text.Json;
using System.Text.Json.Serialization;

namespace InputConfig.Core.Models;

public interface IRawHolder { JsonElement? Raw { get; set; } }

/// <summary>Unknown fields (written by the Mac app for features this build does not have) ride along in
/// <see cref="Extra"/> and are written back, so a preset edited on Windows keeps everything the Mac app put in it.</summary>
public class InputEvent
{
    public InputType Type { get; set; }
    public int Index { get; set; }
    public AxisDirection? AxisDirection { get; set; }
    public HatDirection? HatDirection { get; set; }
    public MIDIInputKind? MidiKind { get; set; }
    public int? MidiChannel { get; set; }
    public string? MidiDeviceID { get; set; }
    public MIDICCMode? MidiCCMode { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>Identity of the physical control, ignoring direction-independent extras.</summary>
    [JsonIgnore]
    public string Key => $"{Type}:{Index}:{AxisDirection}:{HatDirection}:{MidiKind}:{MidiChannel}";

    public static InputEvent Button(int i) => new() { Type = InputType.Button, Index = i };
    public static InputEvent Axis(int i, AxisDirection? d) => new() { Type = InputType.Axis, Index = i, AxisDirection = d };
    public static InputEvent Hat(int i, HatDirection d) => new() { Type = InputType.Hat, Index = i, HatDirection = d };
}

public class OutputAction : IRawHolder
{
    [JsonIgnore] public JsonElement? Raw { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public OutputType Type { get; set; }
    public int? KeyCode { get; set; }
    public int? MouseButtonIndex { get; set; }
    public double? ClickX { get; set; }
    public double? ClickY { get; set; }
    public MouseAxis? MouseAxis { get; set; }
    public MouseDirection? MouseDirection { get; set; }
    public int? Speed { get; set; }
    public int? MidiNote { get; set; }
    public int? MidiVelocity { get; set; }
    public int? MidiCCNumber { get; set; }
    public int? MidiCCValue { get; set; }
    public int? MidiChannel { get; set; }
    public int? MidiProgramNumber { get; set; }
    public MIDITransport? MidiTransport { get; set; }
    public string? Text { get; set; }
    public AppActionKind? AppActionKind { get; set; }
    public Guid? TargetPresetID { get; set; }
    public SystemActionKind? SystemActionKind { get; set; }
    public MouseDirection? StepVertical { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    [JsonIgnore] public MouseAxis ResolvedAxis => MouseAxis ?? Models.MouseAxis.Vertical;
    [JsonIgnore] public MouseDirection ResolvedDirection => MouseDirection ?? Models.MouseDirection.Negative;
}

public class MacroStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public OutputAction Action { get; set; } = new();
    public int DelayMs { get; set; } = 50;
    public int HoldMs { get; set; } = 50;
    public MacroStepKind? EventKind { get; set; }
    public List<int>? Modifiers { get; set; }
    public int? Count { get; set; }
    public Guid? WatchID { get; set; }
    public int? TimeoutMs { get; set; }
    public bool? ContinueOnTimeout { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>Same arithmetic as the Mac app: ms divided by speed (0.25 to 4), spread by jitter, capped at 30 s.</summary>
    public static double PlaybackSeconds(int ms, double speed, int jitterPercent, double roll)
    {
        if (ms <= 0) return 0;
        double rate = double.IsFinite(speed) && speed > 0 ? Math.Clamp(speed, 0.25, 4) : 1;
        double spread = Math.Clamp(jitterPercent, 0, 50) / 100.0;
        double r = double.IsFinite(roll) ? Math.Clamp(roll, -1, 1) : 0;
        return Math.Clamp(ms / 1000.0 / rate * (1 + spread * r), 0, 30);
    }
}

public class BindingModel : IRawHolder
{
    [JsonIgnore] public JsonElement? Raw { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public InputEvent Input { get; set; } = new();
    public List<OutputAction> Outputs { get; set; } = new();
    public float? Deadzone { get; set; }
    public float? OuterDeadzone { get; set; }
    public bool? InvertAxis { get; set; }
    public bool? ToggleMode { get; set; }
    public bool? TurboEnabled { get; set; }
    public int? TurboRate { get; set; }
    public int? TurboIntervalMs { get; set; }
    public int? TurboJitterMs { get; set; }
    public int? TurboMaxCount { get; set; }
    public SensitivityCurve? SensitivityCurve { get; set; }
    public int? RepeatCount { get; set; }
    public int? RepeatDelayMs { get; set; }
    public bool? VariableSensitivity { get; set; }
    public int? RampMs { get; set; }
    public bool? HapticEnabled { get; set; }
    public float? HapticIntensity { get; set; }
    public int? HapticDurationMs { get; set; }
    public List<MacroStep>? MacroSteps { get; set; }
    public double? MacroSpeed { get; set; }
    public int? MacroJitterPercent { get; set; }
    public bool? MacroLoop { get; set; }
    public bool? MacroInterruptOnRelease { get; set; }
    public List<OutputAction>? HoldOutputs { get; set; }
    public int? HoldThresholdMs { get; set; }
    public List<OutputAction>? DoubleTapOutputs { get; set; }
    public int? DoubleTapWindowMs { get; set; }
    public List<OutputAction>? TripleTapOutputs { get; set; }
    public string? Note { get; set; }
    public string? Section { get; set; }
    public InputEvent? ModifierInput { get; set; }
    public bool? FullTravel { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public class JoystickMapping
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Tag { get; set; } = "";
    public List<BindingModel> Bindings { get; set; } = new();
    public bool IsExpanded { get; set; } = true;
    public string? CustomName { get; set; }
    public SlotInputKind InputKind { get; set; } = SlotInputKind.Auto;
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public class Preset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled";
    public string Tag { get; set; } = "";
    public List<JoystickMapping> Joysticks { get; set; } = new();
    public string Filename { get; set; } = "";
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    public Guid? GroupID { get; set; }
    public string Notes { get; set; } = "";
    public int? SortOrder { get; set; }
    public int FormatVersion { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}
