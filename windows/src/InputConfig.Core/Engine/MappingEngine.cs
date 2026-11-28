using InputConfig.Core.Models;

namespace InputConfig.Core.Engine;

/// <summary>Turns controller and MIDI input into keyboard, mouse, MIDI and system output according to a preset.
/// Drive it by calling <see cref="Tick"/> about 120 times a second from one thread; MIDI input may be queued from any thread.</summary>
public sealed class MappingEngine
{
    private readonly IControllerSource _source;
    private readonly IOutputSink _sink;
    private readonly EngineSettings _settings;
    private readonly Random _rng = new();

    private sealed class Row
    {
        public BindingModel B = null!;
        public int Slot;
        public bool Down, Latched, Turbo, TurboPhaseDown, HoldPending, HoldFired, MacroRunning, MacroStopRequested;
        public double PressTime, NextTurbo;
        public int TurboCount, Taps;
        public float Magnitude, Side = 1;
        public double RampStart;
        public double CarryX, CarryY, WheelCarry;
        public int LastCC = -1;
        public bool Unsupported;
        public string Describe => $"slot {Slot + 1}: {B.Input.Type} {B.Input.Index}";
    }

    private sealed record Sched(double At, object Owner, Action Run);

    private readonly List<Row> _rows = new();
    private readonly Dictionary<string, List<Row>> _chordsByInput = new();
    private readonly List<Sched> _sched = new();
    private readonly Dictionary<object, List<OutputAction>> _held = new();
    private readonly Dictionary<int, int> _keyCount = new();
    private readonly Dictionary<int, int> _buttonCount = new();
    private readonly HashSet<object> _precision = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<MidiMessage> _midiIn = new();
    private readonly ControllerState?[] _lastState = new ControllerState?[8];
    private readonly Dictionary<(int ch, int note), int> _notes = new();
    private readonly Dictionary<(int ch, int cc), int> _ccs = new();
    private readonly Dictionary<int, int> _bend = new(), _pressure = new();
    private readonly Dictionary<string, double> _pulses = new();
    private double _now, _lastTick;
    private bool _paused;

    public bool Running { get; private set; }
    public Preset? Preset { get; private set; }
    public event EventHandler<AppActionEventArgs>? AppActionRequested;
    public event Action<string>? Log;
    /// <summary>Rows this build cannot act on (Mac-only inputs such as the trackpad or screen regions).</summary>
    public IReadOnlyList<string> UnsupportedRows => _unsupported;
    private readonly List<string> _unsupported = new();

    public MappingEngine(IControllerSource source, IOutputSink sink, EngineSettings? settings = null)
    {
        _source = source; _sink = sink; _settings = settings ?? new EngineSettings();
    }

    // ---------------------------------------------------------------- lifecycle

    public void Start(Preset preset, double now)
    {
        Stop();
        Preset = preset; _now = now; _lastTick = now; _paused = false;
        _unsupported.Clear();
        for (int s = 0; s < preset.Joysticks.Count; s++)
            foreach (var b in preset.Joysticks[s].Bindings)
            {
                if (b.Raw != null) { _unsupported.Add($"slot {s + 1}: a row from a newer version"); continue; }
                var row = new Row { B = b, Slot = s };
                if (!IsSupported(b.Input)) { row.Unsupported = true; _unsupported.Add(row.Describe); }
                _rows.Add(row);
                if (b.ModifierInput != null)
                {
                    var k = s + "|" + b.Input.Key;
                    if (!_chordsByInput.TryGetValue(k, out var l)) _chordsByInput[k] = l = new();
                    l.Add(row);
                }
            }
        Running = true;
    }

    public void Stop()
    {
        ReleaseEverything();
        _rows.Clear(); _chordsByInput.Clear(); _sched.Clear();
        Running = false; Preset = null;
    }

    private static bool IsSupported(InputEvent i) => i.Type is InputType.Button or InputType.Axis or InputType.Hat or InputType.Midi;

    public void EmergencyStop() { ReleaseEverything(); foreach (var r in _rows) { r.Down = r.Latched = r.Turbo = r.MacroRunning = r.HoldPending = false; } }

    private void ReleaseEverything()
    {
        foreach (var owner in _held.Keys.ToList()) ReleaseAll(owner);
        foreach (var vk in _keyCount.Keys.ToList()) _sink.Key(vk, false);
        foreach (var b in _buttonCount.Keys.ToList()) _sink.MouseButton(b, false);
        _keyCount.Clear(); _buttonCount.Clear(); _held.Clear(); _sched.Clear(); _precision.Clear();
    }

    // ---------------------------------------------------------------- MIDI input

    public void QueueMidi(MidiMessage m) => _midiIn.Enqueue(m);

    private void DrainMidi()
    {
        while (_midiIn.TryDequeue(out var m))
        {
            int ch = (m.Status & 0x0F) + 1;
            switch (m.Status & 0xF0)
            {
                case 0x90 when m.Data2 > 0: _notes[(ch, m.Data1)] = m.Data2; break;
                case 0x90: case 0x80: _notes.Remove((ch, m.Data1)); break;
                case 0xB0: _ccs[(ch, m.Data1)] = m.Data2; _pulses[$"cc:{ch}:{m.Data1}"] = _now; break;
                case 0xC0: _pulses[$"pc:{ch}:{m.Data1}"] = _now; break;
                case 0xD0: _pressure[ch] = m.Data1; break;
                case 0xE0: _bend[ch] = m.Data1 | (m.Data2 << 7); break;
                case 0xF0:
                    if (m.Status is 0xFA or 0xFB or 0xFC) _pulses[$"tr:{m.Status}"] = _now;
                    break;
            }
        }
    }

    // ---------------------------------------------------------------- tick

    public void Tick(double now)
    {
        if (!Running) return;
        double dt = Math.Clamp(now - _lastTick, 0, 0.1);
        _lastTick = now; _now = now;
        DrainMidi();
        for (int s = 0; s < _lastState.Length && s < _source.SlotCount; s++) _lastState[s] = _source.Read(s);

        foreach (var row in _rows)
        {
            if (row.Unsupported) continue;
            var (pressed, mag, side) = Read(row);
            row.Magnitude = mag; row.Side = side;
            pressed = ApplyChords(row, pressed);
            Step(row, pressed);
            if (row.Down || row.Latched) Continuous(row, dt);
            TickRow(row);
        }
        RunScheduled();
    }

    private void RunScheduled()
    {
        for (int guard = 0; guard < 1000; guard++)
        {
            int idx = -1; double best = double.MaxValue;
            for (int i = 0; i < _sched.Count; i++) if (_sched[i].At <= _now && _sched[i].At < best) { best = _sched[i].At; idx = i; }
            if (idx < 0) return;
            var s = _sched[idx]; _sched.RemoveAt(idx); s.Run();
        }
    }

    private void At(double t, object owner, Action a) => _sched.Add(new Sched(t, owner, a));
    private void Cancel(object owner) => _sched.RemoveAll(s => ReferenceEquals(s.Owner, owner));

    // ---------------------------------------------------------------- reading inputs

    private (bool pressed, float mag, float side) Read(Row r)
    {
        var b = r.B; var i = b.Input;
        switch (i.Type)
        {
            case InputType.Button:
            {
                var st = StateOf(r.Slot); if (st == null) return (false, 0, 1);
                float v = i.Index is >= 0 and < 32 ? st.Buttons[i.Index] : 0;
                return (v > 0.5f, v > 0.5f ? 1 : 0, 1);
            }
            case InputType.Hat:
            {
                var st = StateOf(r.Slot); if (st == null || i.Index is < 0 or >= 4) return (false, 0, 1);
                float x = st.HatX[i.Index], y = st.HatY[i.Index];
                bool on = (i.HatDirection ?? HatDirection.Up) switch
                {
                    HatDirection.Up => y > 0.5f, HatDirection.Down => y < -0.5f, HatDirection.Left => x < -0.5f, _ => x > 0.5f,
                };
                return (on, on ? 1 : 0, 1);
            }
            case InputType.Axis:
            {
                var st = StateOf(r.Slot); if (st == null || i.Index is < 0 or >= 16) return (false, 0, 1);
                float raw = st.Axes[i.Index];
                if (b.InvertAxis == true) raw = -raw;
                float mag;
                if (b.FullTravel == true) mag = Math.Clamp((raw + 1) / 2, 0, 1);
                else mag = i.AxisDirection switch
                {
                    AxisDirection.Positive => Math.Max(0, raw),
                    AxisDirection.Negative => Math.Max(0, -raw),
                    _ => Math.Abs(raw),
                };
                float dz = b.Deadzone ?? 0.25f;
                bool on = mag >= (r.Down ? dz * 0.9f : dz) && mag > 0;
                float norm = on ? Remap(mag, b) : 0;
                return (on, norm, raw < 0 ? -1 : 1);
            }
            case InputType.Midi: return ReadMidi(r);
        }
        return (false, 0, 1);
    }

    private ControllerState? StateOf(int slot) => slot < _lastState.Length ? _lastState[slot] : null;

    private static float Remap(float mag, BindingModel b)
    {
        float inner = b.Deadzone ?? 0.25f, outer = Math.Max(b.OuterDeadzone ?? 1f, inner + 0.01f);
        float m = Math.Clamp((mag - inner) / (outer - inner), 0, 1);
        return b.SensitivityCurve switch
        {
            SensitivityCurve.Exponential => m * m,
            SensitivityCurve.Aggressive => MathF.Sqrt(m),
            _ => m,
        };
    }

    private (bool, float, float) ReadMidi(Row r)
    {
        var i = r.B.Input; int? chan = i.MidiChannel;
        IEnumerable<int> chans = chan is int only ? new[] { only } : Enumerable.Range(1, 16);
        switch (i.MidiKind ?? MIDIInputKind.Note)
        {
            case MIDIInputKind.Note:
            {
                int vel = 0; foreach (var c in chans) if (_notes.TryGetValue((c, i.Index), out var v)) vel = Math.Max(vel, v);
                return (vel > 0, vel > 0 ? 1 : 0, 1);
            }
            case MIDIInputKind.CC:
            {
                int v = -1; foreach (var c in chans) if (_ccs.TryGetValue((c, i.Index), out var x)) v = Math.Max(v, x);
                if (v < 0) return (false, 0, 1);
                switch (i.MidiCCMode ?? MIDICCMode.Threshold)
                {
                    case MIDICCMode.Centered:
                    {
                        float off = (v - 64) / 64f; float side = off < 0 ? -1 : 1;
                        float mag = Math.Abs(off);
                        bool dirOk = i.AxisDirection == null || (i.AxisDirection == AxisDirection.Positive) == (off >= 0);
                        bool on = dirOk && mag >= (r.B.Deadzone ?? 0.1f);
                        return (on, on ? mag : 0, side);
                    }
                    case MIDICCMode.Relative:
                    case MIDICCMode.Trigger:
                    {
                        bool on = chans.Any(c => _pulses.TryGetValue($"cc:{c}:{i.Index}", out var t) && _now - t < 0.06);
                        return (on, on ? 1 : 0, 1);
                    }
                    default:
                        return (v >= 64, v / 127f, 1);
                }
            }
            case MIDIInputKind.PitchBend:
            {
                int v = 8192; foreach (var c in chans) if (_bend.TryGetValue(c, out var x)) v = x;
                float off = (v - 8192) / 8192f; float mag = Math.Abs(off);
                bool dirOk = i.AxisDirection == null || (i.AxisDirection == AxisDirection.Positive) == (off >= 0);
                bool on = dirOk && mag >= (r.B.Deadzone ?? 0.1f);
                return (on, on ? mag : 0, off < 0 ? -1 : 1);
            }
            case MIDIInputKind.Aftertouch:
            {
                int v = 0; foreach (var c in chans) if (_pressure.TryGetValue(c, out var x)) v = Math.Max(v, x);
                return (v >= 32, v / 127f, 1);
            }
            case MIDIInputKind.ProgramChange:
            {
                bool on = chans.Any(c => _pulses.TryGetValue($"pc:{c}:{i.Index}", out var t) && _now - t < 0.06);
                return (on, on ? 1 : 0, 1);
            }
            default:
            {
                bool on = _pulses.TryGetValue($"tr:{i.Index}", out var t) && _now - t < 0.06;
                return (on, on ? 1 : 0, 1);
            }
        }
    }

    /// <summary>Chords: a row with a second control only fires while that control is held; a plain row on the same
    /// input stays quiet while one of its chord rows is satisfied.</summary>
    private bool ApplyChords(Row r, bool pressed)
    {
        if (r.B.ModifierInput is { } mod)
        {
            if (!pressed) return false;
            return ReadPlain(r.Slot, mod);
        }
        if (pressed && _chordsByInput.TryGetValue(r.Slot + "|" + r.B.Input.Key, out var chords))
            foreach (var c in chords) if (ReadPlain(c.Slot, c.B.ModifierInput!)) return false;
        return pressed;
    }

    private bool ReadPlain(int slot, InputEvent input)
    {
        var tmp = new Row { B = new BindingModel { Input = input }, Slot = slot };
        return Read(tmp).pressed;
    }

    // ---------------------------------------------------------------- row state machine

    private void Step(Row r, bool pressed)
    {
        if (pressed && !r.Down) { r.Down = true; r.PressTime = _now; r.RampStart = _now; OnPress(r); }
        else if (!pressed && r.Down) { r.Down = false; OnRelease(r); }
    }

    private void OnPress(Row r)
    {
        var b = r.B;
        if (b.HapticEnabled == true) _source.Rumble(r.Slot, b.HapticIntensity ?? 0.6f, b.HapticDurationMs ?? 60);
        if (b.ToggleMode == true)
        {
            r.Latched = !r.Latched;
            if (r.Latched) StartOutputs(r); else StopOutputs(r);
            return;
        }
        if (b.MacroSteps is { Count: > 0 })
        {
            if (r.MacroRunning && b.MacroLoop == true) { StopMacro(r); return; }
            StartMacro(r); return;
        }
        if (b.HoldOutputs is { Count: > 0 }) { r.HoldPending = true; r.HoldFired = false; return; }
        if (b.DoubleTapOutputs is { Count: > 0 } || b.TripleTapOutputs is { Count: > 0 }) return;
        StartOutputs(r);
    }

    private void OnRelease(Row r)
    {
        var b = r.B;
        if (b.ToggleMode == true) return;
        if (b.MacroSteps is { Count: > 0 })
        {
            if (b.MacroInterruptOnRelease == true) StopMacro(r);
            return;
        }
        if (b.HoldOutputs is { Count: > 0 })
        {
            if (r.HoldFired) ReleaseAll(r);
            else if (r.HoldPending) Tap(b.Outputs, r);
            r.HoldPending = false; r.HoldFired = false; return;
        }
        if (b.DoubleTapOutputs is { Count: > 0 } || b.TripleTapOutputs is { Count: > 0 })
        {
            r.Taps++;
            double window = (b.DoubleTapWindowMs ?? 300) / 1000.0;
            Cancel(r);
            if (r.Taps >= 3 && b.TripleTapOutputs is { Count: > 0 }) { ResolveTaps(r); return; }
            At(_now + window, r, () => ResolveTaps(r));
            return;
        }
        StopOutputs(r);
    }

    private void ResolveTaps(Row r)
    {
        var b = r.B; int n = r.Taps; r.Taps = 0;
        if (n <= 1) Tap(b.Outputs, r);
        else if (n == 2) { if (b.DoubleTapOutputs is { Count: > 0 }) Tap(b.DoubleTapOutputs, r); else { Tap(b.Outputs, r); At(_now + 0.08, r, () => Tap(b.Outputs, r)); } }
        else Tap(b.TripleTapOutputs is { Count: > 0 } ? b.TripleTapOutputs : (b.DoubleTapOutputs is { Count: > 0 } ? b.DoubleTapOutputs : b.Outputs), r);
    }

    private void TickRow(Row r)
    {
        var b = r.B;
        if (r.HoldPending && !r.HoldFired && r.Down && _now - r.PressTime >= (b.HoldThresholdMs ?? 300) / 1000.0)
        {
            r.HoldFired = true; r.HoldPending = false;
            foreach (var o in b.HoldOutputs!) Press(o, r);
        }
        if (r.Turbo && (r.Down || r.Latched) && _now >= r.NextTurbo)
        {
            if (b.TurboMaxCount is > 0 && r.TurboCount >= b.TurboMaxCount) { r.Turbo = false; ReleaseAll(r); return; }
            if (r.TurboPhaseDown) { ReleaseDiscrete(r); r.TurboPhaseDown = false; }
            else { PressDiscrete(r); r.TurboPhaseDown = true; r.TurboCount++; }
            double interval = (b.TurboIntervalMs ?? (int)(1000.0 / Math.Max(1, b.TurboRate ?? 10))) / 1000.0;
            double jitter = (b.TurboJitterMs ?? 0) / 1000.0 * (_rng.NextDouble() * 2 - 1);
            r.NextTurbo = _now + Math.Max(0.01, interval / 2 + jitter / 2);
        }
    }

    // ---------------------------------------------------------------- starting and stopping outputs

    private static bool IsContinuous(OutputAction o) => o.Type is OutputType.MouseMotion or OutputType.MouseWheel or OutputType.MidiCC or OutputType.MidiPitchBend;

    private void StartOutputs(Row r)
    {
        var b = r.B;
        if (b.TurboEnabled == true)
        {
            r.Turbo = true; r.TurboCount = 0; r.TurboPhaseDown = false; r.NextTurbo = _now; return;
        }
        if (b.RepeatCount is > 1)
        {
            double d = (b.RepeatDelayMs ?? 100) / 1000.0;
            for (int i = 0; i < b.RepeatCount; i++) { int k = i; At(_now + i * d, r, () => Tap(b.Outputs, r)); }
            return;
        }
        PressDiscrete(r);
    }

    private void StopOutputs(Row r)
    {
        r.Turbo = false;
        Cancel(r);
        ReleaseAll(r);
    }

    private void PressDiscrete(Row r) { foreach (var o in r.B.Outputs) if (!IsContinuous(o)) Press(o, r); }
    private void ReleaseDiscrete(Row r)
    {
        if (!_held.TryGetValue(r, out var list)) return;
        foreach (var o in list.Where(o => !IsContinuous(o)).ToList()) Release(o, r);
    }

    private void Tap(List<OutputAction> outputs, object owner, double holdSeconds = 0.04)
    {
        foreach (var o in outputs) if (!IsContinuous(o)) Press(o, owner);
        At(_now + holdSeconds, owner, () => { foreach (var o in outputs) if (!IsContinuous(o)) Release(o, owner); });
    }

    // ---------------------------------------------------------------- continuous outputs

    private void Continuous(Row r, double dt)
    {
        if (_paused) return;
        var b = r.B;
        bool variable = b.VariableSensitivity ?? (b.Input.Type is InputType.Axis or InputType.Midi);
        float mag = variable ? r.Magnitude : 1f;
        if (mag <= 0) return;
        if (b.RampMs is > 0 && b.Input.Type == InputType.Axis)
            mag *= (float)Math.Clamp((_now - r.RampStart) * 1000.0 / b.RampMs.Value, 0.15, 1);
        double precision = _precision.Count > 0 ? 0.25 : 1.0;
        bool bothWays = b.Input.Type == InputType.Axis && b.Input.AxisDirection == null;

        foreach (var o in b.Outputs)
        {
            int speed = Math.Max(1, o.Speed ?? 6);
            double sign = o.ResolvedDirection == MouseDirection.Positive ? 1 : -1;
            if (bothWays) sign *= r.Side;
            switch (o.Type)
            {
                case OutputType.MouseMotion:
                {
                    double px = speed * 150.0 * mag * dt * _settings.PointerSpeed * precision * sign;
                    if (o.ResolvedAxis == MouseAxis.Horizontal) { r.CarryX += px; int w = (int)r.CarryX; r.CarryX -= w; if (w != 0) _sink.MouseMove(w, 0); }
                    else { r.CarryY += px; int w = (int)r.CarryY; r.CarryY -= w; if (w != 0) _sink.MouseMove(0, w); }
                    break;
                }
                case OutputType.MouseWheel:
                {
                    // Scrolling up is the "negative" direction, as for pointer motion; wheel units are positive up.
                    double units = speed * 100.0 * mag * dt * _settings.ScrollSpeed * -sign;
                    r.WheelCarry += units; int w = (int)r.WheelCarry; r.WheelCarry -= w;
                    if (w != 0) { if (o.ResolvedAxis == MouseAxis.Vertical) _sink.Wheel(w, 0); else _sink.Wheel(0, -w); }
                    break;
                }
                case OutputType.MidiCC:
                {
                    int v = Math.Clamp((int)Math.Round(mag * 127), 0, 127);
                    if (v != r.LastCC)
                    {
                        r.LastCC = v;
                        _sink.Midi(new MidiMessage((byte)(0xB0 | ((o.MidiChannel ?? 1) - 1) & 0x0F), (byte)(o.MidiCCNumber ?? 1), (byte)v));
                    }
                    break;
                }
            }
        }
    }

    // ---------------------------------------------------------------- macros

    private void StartMacro(Row r)
    {
        var b = r.B; r.MacroRunning = true; r.MacroStopRequested = false;
        double speed = b.MacroSpeed ?? 1; int jit = b.MacroJitterPercent ?? 0;
        double t = _now;
        double Secs(int ms) => MacroStep.PlaybackSeconds(ms, speed, jit, _rng.NextDouble() * 2 - 1);
        foreach (var step in b.MacroSteps!)
        {
            var kind = step.EventKind ?? MacroStepKind.Tap;
            t += Secs(step.DelayMs);
            var pressed = new List<OutputAction>();
            if (step.Action.Type == OutputType.Key && step.Modifiers is { Count: > 0 })
                pressed.AddRange(step.Modifiers.Select(m => new OutputAction { Type = OutputType.Key, KeyCode = m }));
            pressed.Add(step.Action);
            int count = Math.Clamp(step.Count ?? 1, 1, 100);
            switch (kind)
            {
                case MacroStepKind.Tap:
                {
                    double hold = Secs(step.HoldMs);
                    At(t, r, () => { foreach (var o in pressed) Press(o, r, count); });
                    At(t + hold, r, () => { foreach (var o in Enumerable.Reverse(pressed)) Release(o, r); });
                    t += hold; break;
                }
                case MacroStepKind.Down: At(t, r, () => { foreach (var o in pressed) Press(o, r, count); }); break;
                case MacroStepKind.Up: At(t, r, () => { foreach (var o in Enumerable.Reverse(pressed)) Release(o, r); }); break;
                case MacroStepKind.MoveTo:
                    if (step.Action.ClickX is double x && step.Action.ClickY is double y) At(t, r, () => _sink.MouseMoveTo((int)x, (int)y));
                    break;
                case MacroStepKind.Wait: case MacroStepKind.WaitFor: break;
            }
        }
        At(t + 0.001, r, () =>
        {
            r.MacroRunning = false;
            if (b.MacroLoop == true && !r.MacroStopRequested) StartMacro(r);
        });
    }

    private void StopMacro(Row r) { r.MacroStopRequested = true; r.MacroRunning = false; Cancel(r); ReleaseAll(r); }

    // ---------------------------------------------------------------- pressing and releasing a single output

    private void Press(OutputAction o, object owner, int count = 1)
    {
        if (o.Raw != null) return;   // an output from a newer version, kept in the file but not acted on
        if (_paused && !(o.Type == OutputType.AppAction && o.AppActionKind is AppActionKind.TogglePauseOutputs or AppActionKind.EmergencyStop)) return;
        switch (o.Type)
        {
            case OutputType.Key:
                if (o.KeyCode is int hid && KeyMap.HidToVk(hid, _settings.CommandIsControl) is int vk)
                { Hold(owner, o); if (_keyCount.GetValueOrDefault(vk) == 0) _sink.Key(vk, true); _keyCount[vk] = _keyCount.GetValueOrDefault(vk) + 1; }
                else if (o.KeyCode is int unk) Log?.Invoke($"Key code {unk} has no Windows equivalent.");
                break;
            case OutputType.MouseButton:
            {
                int btn = o.MouseButtonIndex ?? 0;
                if (o.ClickX is double x && o.ClickY is double y) _sink.MouseMoveTo((int)x, (int)y);
                Hold(owner, o); if (_buttonCount.GetValueOrDefault(btn) == 0) _sink.MouseButton(btn, true);
                _buttonCount[btn] = _buttonCount.GetValueOrDefault(btn) + 1; break;
            }
            case OutputType.MouseWheelStep:
            {
                int units = 120 * Math.Max(1, count);
                int dir = o.ResolvedDirection == MouseDirection.Negative ? 1 : -1;
                if (o.ResolvedAxis == MouseAxis.Vertical) _sink.Wheel(dir * units, 0); else _sink.Wheel(0, -dir * units);
                break;
            }
            case OutputType.MouseStep:
            {
                int dist = o.Speed ?? 10; int sgn = o.ResolvedDirection == MouseDirection.Positive ? 1 : -1;
                int dx = 0, dy = 0;
                if (o.ResolvedAxis == MouseAxis.Horizontal) { dx = sgn * dist; if (o.StepVertical is { } v) dy = (v == MouseDirection.Positive ? 1 : -1) * dist; }
                else { dy = sgn * dist; if (o.StepVertical is { } h) dx = (h == MouseDirection.Positive ? 1 : -1) * dist; }
                _sink.MouseMove(dx, dy); break;
            }
            case OutputType.TypeText: if (!string.IsNullOrEmpty(o.Text)) _sink.TypeText(o.Text); break;
            case OutputType.MidiNote:
                Hold(owner, o);
                _sink.Midi(new((byte)(0x90 | (((o.MidiChannel ?? 1) - 1) & 0x0F)), (byte)(o.MidiNote ?? 60), (byte)(o.MidiVelocity ?? 100))); break;
            case OutputType.MidiCC:
                _sink.Midi(new((byte)(0xB0 | (((o.MidiChannel ?? 1) - 1) & 0x0F)), (byte)(o.MidiCCNumber ?? 1), (byte)(o.MidiCCValue ?? 127))); break;
            case OutputType.MidiProgramChange:
                _sink.Midi(new((byte)(0xC0 | (((o.MidiChannel ?? 1) - 1) & 0x0F)), (byte)(o.MidiProgramNumber ?? 0), 0)); break;
            case OutputType.MidiTransport:
                _sink.Midi(new((o.MidiTransport ?? MIDITransport.Start) switch { MIDITransport.Start => (byte)0xFA, MIDITransport.Continue => (byte)0xFB, _ => (byte)0xFC }, 0, 0)); break;
            case OutputType.SystemAction:
                if (o.SystemActionKind is { } k && !_sink.SystemAction(k, o.Text)) Log?.Invoke($"System function '{k}' is not available on Windows.");
                break;
            case OutputType.AppAction: AppAction(o, owner, true); break;
            case OutputType.MouseMotion: case OutputType.MouseWheel: case OutputType.MidiPitchBend: break;
            default: Log?.Invoke($"Output '{o.Type}' is not supported on Windows."); break;
        }
    }

    private void Release(OutputAction o, object owner)
    {
        if (!Unhold(owner, o)) return;
        switch (o.Type)
        {
            case OutputType.Key:
                if (o.KeyCode is int hid && KeyMap.HidToVk(hid, _settings.CommandIsControl) is int vk && _keyCount.TryGetValue(vk, out var kn))
                { if (kn <= 1) { _keyCount.Remove(vk); _sink.Key(vk, false); } else _keyCount[vk] = kn - 1; }
                break;
            case OutputType.MouseButton:
            {
                int btn = o.MouseButtonIndex ?? 0;
                if (_buttonCount.TryGetValue(btn, out var n)) { if (n <= 1) { _buttonCount.Remove(btn); _sink.MouseButton(btn, false); } else _buttonCount[btn] = n - 1; }
                break;
            }
            case OutputType.MidiNote:
                _sink.Midi(new((byte)(0x80 | (((o.MidiChannel ?? 1) - 1) & 0x0F)), (byte)(o.MidiNote ?? 60), 0)); break;
            case OutputType.AppAction: AppAction(o, owner, false); break;
        }
    }

    private void ReleaseAll(object owner)
    {
        if (!_held.TryGetValue(owner, out var list)) return;
        foreach (var o in list.ToList().AsEnumerable().Reverse()) Release(o, owner);
        _held.Remove(owner);
    }

    private void Hold(object owner, OutputAction o)
    {
        if (!_held.TryGetValue(owner, out var l)) _held[owner] = l = new();
        l.Add(o);
    }

    private bool Unhold(object owner, OutputAction o)
    {
        if (!_held.TryGetValue(owner, out var l)) return false;
        int i = l.FindIndex(x => ReferenceEquals(x, o) || (x.Type == o.Type && x.KeyCode == o.KeyCode && x.MouseButtonIndex == o.MouseButtonIndex && x.MidiNote == o.MidiNote && x.AppActionKind == o.AppActionKind));
        if (i < 0) return false;
        l.RemoveAt(i); if (l.Count == 0) _held.Remove(owner);
        return true;
    }

    private void AppAction(OutputAction o, object owner, bool press)
    {
        var kind = o.AppActionKind; if (kind == null) return;
        switch (kind)
        {
            case AppActionKind.HoldPrecision: if (press) _precision.Add(owner); else _precision.Remove(owner); return;
            case AppActionKind.TogglePauseOutputs: if (press) { _paused = !_paused; if (_paused) ReleaseEverything(); } return;
            case AppActionKind.EmergencyStop: if (press) EmergencyStop(); return;
            case AppActionKind.CenterPointer: if (press) _sink.CenterPointer(); return;
            case AppActionKind.ActivatePreset: case AppActionKind.NextPreset: case AppActionKind.PreviousPreset: case AppActionKind.Deactivate:
                if (press) AppActionRequested?.Invoke(this, new AppActionEventArgs { Kind = kind.Value, TargetPresetID = o.TargetPresetID });
                return;
            default: if (press) Log?.Invoke($"App action '{kind}' is not available on Windows."); return;
        }
    }
}
