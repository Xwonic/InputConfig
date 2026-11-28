using InputConfig.Core.Json;

namespace InputConfig.Core.Models;

public enum InputType
{
    [Raw("btn")] Button, [Raw("axi")] Axis, [Raw("hat")] Hat, [Raw("tpd")] Touchpad, [Raw("tpr")] TouchpadRegion,
    [Raw("mtn")] Motion, [Raw("ekb")] ExtKey, [Raw("ems")] ExtMouse, [Raw("crg")] CursorRegion, [Raw("srg")] StickRegion,
    [Raw("tpg")] TouchpadGesture, [Raw("cht")] ChassisTap, [Raw("sgs")] StickGesture, [Raw("bsq")] ButtonSequence,
    [Raw("ksq")] KeySequence, [Raw("mid")] Midi, [Raw("spx")] ScreenPixel, [Raw("stx")] ScreenText, [Raw("vph")] VoicePhrase,
}

public enum OutputType
{
    [Raw("key")] Key, [Raw("mbt")] MouseButton, [Raw("mou")] MouseMotion, [Raw("whe")] MouseWheel, [Raw("whs")] MouseWheelStep,
    [Raw("mst")] MouseStep, [Raw("mni")] MidiNote, [Raw("mcc")] MidiCC, [Raw("mpb")] MidiPitchBend, [Raw("mpc")] MidiProgramChange,
    [Raw("mtr")] MidiTransport, [Raw("txt")] TypeText, [Raw("app")] AppAction, [Raw("avl")] AbsoluteVolume,
    [Raw("sys")] SystemAction, [Raw("lit")] LightBar, [Raw("cpf")] ControllerProfile,
}

public enum AxisDirection { [Raw("+", "positive")] Positive, [Raw("-", "negative")] Negative }
public enum MouseDirection { [Raw("+", "positive")] Positive, [Raw("-", "negative")] Negative }
public enum HatDirection { [Raw("U")] Up, [Raw("R")] Right, [Raw("D")] Down, [Raw("L")] Left }
public enum MouseAxis { Horizontal = 0, Vertical = 1 }

public enum SensitivityCurve { [Raw("linear")] Linear, [Raw("exponential")] Exponential, [Raw("aggressive")] Aggressive }

public enum MacroStepKind
{
    [Raw("tap")] Tap, [Raw("down")] Down, [Raw("up")] Up, [Raw("wait")] Wait, [Raw("moveTo")] MoveTo, [Raw("waitFor")] WaitFor,
}

public enum MIDIInputKind
{
    [Raw("note")] Note, [Raw("cc")] CC, [Raw("pitchBend")] PitchBend, [Raw("programChange")] ProgramChange,
    [Raw("aftertouch")] Aftertouch, [Raw("transport")] Transport,
}

public enum MIDICCMode { [Raw("threshold")] Threshold, [Raw("centered")] Centered, [Raw("relative")] Relative, [Raw("trigger")] Trigger }

public enum MIDITransport { [Raw("start")] Start, [Raw("stop")] Stop, [Raw("continue")] Continue }

public enum SlotInputKind
{
    [Raw("auto")] Auto, [Raw("controller")] Controller, [Raw("keyboard")] Keyboard, [Raw("touchpad")] Touchpad,
    [Raw("mouse")] Mouse, [Raw("midi")] Midi, [Raw("screen")] Screen,
}

public enum AppActionKind
{
    [Raw("act")] ActivatePreset, [Raw("next")] NextPreset, [Raw("prev")] PreviousPreset, [Raw("off")] Deactivate,
    [Raw("pause")] TogglePauseOutputs, [Raw("mutemotion")] HoldMuteMotion, [Raw("togglemotion")] ToggleMotion,
    [Raw("holdmotion")] HoldEnableMotion, [Raw("estop")] EmergencyStop, [Raw("rezero")] RezeroMotion,
    [Raw("center")] CenterPointer, [Raw("precise")] HoldPrecision, [Raw("savept")] SavePointer, [Raw("retpt")] ReturnPointer,
    [Raw("nextscreen")] NextScreenPointer,
}

public enum SystemActionKind
{
    [Raw("vup")] VolumeUp, [Raw("vdn")] VolumeDown, [Raw("mut")] MuteToggle, [Raw("mic")] MicrophoneToggle,
    [Raw("mih")] MicrophoneOnWhileHeld, [Raw("mim")] MicrophoneMutedWhileHeld, [Raw("ply")] PlayPause, [Raw("nxt")] NextTrack,
    [Raw("prv")] PreviousTrack, [Raw("bup")] BrightnessUp, [Raw("bdn")] BrightnessDown, [Raw("kbu")] KeyboardBrightnessUp,
    [Raw("kbd")] KeyboardBrightnessDown, [Raw("dct")] StartDictation, [Raw("spk")] SpeakSelection, [Raw("zom")] ZoomToggle,
    [Raw("zmi")] ZoomIn, [Raw("zmo")] ZoomOut, [Raw("mct")] MissionControl, [Raw("lpd")] Launchpad, [Raw("spt")] Spotlight,
    [Raw("lck")] LockScreen, [Raw("scr")] ScreenshotMenu, [Raw("sct")] RunShortcut, [Raw("opa")] OpenApp, [Raw("our")] OpenURL,
}
