using InputConfig.Core.Models;

namespace InputConfig.Core;

/// <summary>Human-readable names for rows and outputs, for the editor and the command-line tool.</summary>
public static class Describe
{
    private static readonly string[] ButtonNames = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Menu", "Guide", "L3", "R3" };
    private static readonly string[] AxisNames = { "Left stick X", "Left stick Y", "Right stick X", "Right stick Y", "Left trigger", "Right trigger" };

    public static string Input(InputEvent i)
    {
        switch (i.Type)
        {
            case InputType.Button: return i.Index < ButtonNames.Length ? ButtonNames[i.Index] : $"Button {i.Index}";
            case InputType.Axis:
            {
                var n = i.Index < AxisNames.Length ? AxisNames[i.Index] : $"Axis {i.Index}";
                return i.AxisDirection switch { Models.AxisDirection.Positive => n + " +", Models.AxisDirection.Negative => n + " -", _ => n };
            }
            case InputType.Hat: return "D-pad " + (i.HatDirection ?? Models.HatDirection.Up);
            case InputType.Midi:
            {
                var ch = i.MidiChannel is int c ? $"ch{c}" : "any ch";
                return (i.MidiKind ?? MIDIInputKind.Note) switch
                {
                    MIDIInputKind.Note => $"MIDI note {NoteName(i.Index)} ({ch})",
                    MIDIInputKind.CC => $"MIDI CC {i.Index} ({ch})",
                    MIDIInputKind.PitchBend => $"MIDI pitch bend ({ch})",
                    MIDIInputKind.ProgramChange => $"MIDI program {i.Index} ({ch})",
                    MIDIInputKind.Aftertouch => $"MIDI aftertouch ({ch})",
                    _ => "MIDI transport",
                };
            }
            default: return $"{i.Type} (Mac only)";
        }
    }

    public static string Output(OutputAction o) => o.Raw != null ? "(from a newer version)" : o.Type switch
    {
        OutputType.Key => o.KeyCode is int k ? KeyMap.Name(k) : "Key",
        OutputType.MouseButton => (o.MouseButtonIndex ?? 0) switch { 0 => "Left click", 1 => "Right click", 2 => "Middle click", var n => $"Mouse button {n}" },
        OutputType.MouseMotion => $"Mouse {Dir(o)} ({o.Speed ?? 6}x)",
        OutputType.MouseWheel => $"Scroll {Dir(o, wheel: true)} ({o.Speed ?? 6}x)",
        OutputType.MouseWheelStep => $"Scroll step {Dir(o, wheel: true)}",
        OutputType.MouseStep => $"Move {Dir(o)} {o.Speed ?? 10} px",
        OutputType.TypeText => $"Type \"{Trim(o.Text)}\"",
        OutputType.MidiNote => $"MIDI note {NoteName(o.MidiNote ?? 60)} ch{o.MidiChannel ?? 1}",
        OutputType.MidiCC => $"MIDI CC {o.MidiCCNumber ?? 1} ch{o.MidiChannel ?? 1}",
        OutputType.MidiProgramChange => $"MIDI program {o.MidiProgramNumber ?? 0}",
        OutputType.MidiTransport => $"MIDI {o.MidiTransport ?? MIDITransport.Start}",
        OutputType.SystemAction => $"System: {o.SystemActionKind}",
        OutputType.AppAction => $"App: {o.AppActionKind}",
        _ => $"{o.Type} (Mac only)",
    };

    public static string Binding(BindingModel b)
    {
        if (b.Raw != null) return "(a row from a newer version, kept as is)";
        var outs = b.MacroSteps is { Count: > 0 } ? $"macro of {b.MacroSteps.Count} steps" : string.Join(" + ", b.Outputs.Select(Output));
        return $"{Input(b.Input)}  →  {outs}";
    }

    private static string Dir(OutputAction o, bool wheel = false)
    {
        bool pos = o.ResolvedDirection == MouseDirection.Positive;
        return o.ResolvedAxis == MouseAxis.Horizontal ? (pos ? "right" : "left") : (pos ? "down" : "up");
    }

    private static string Trim(string? s) => s == null ? "" : s.Length > 18 ? s[..18] + "…" : s;

    public static string NoteName(int n)
    {
        string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        return names[((n % 12) + 12) % 12] + (n / 12 - 1);
    }
}
