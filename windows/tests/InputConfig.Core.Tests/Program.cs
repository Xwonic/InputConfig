using System.Text.Json;
using InputConfig.Core.Engine;
using InputConfig.Core.Json;
using InputConfig.Core.Models;

// A dependency-free test runner (the build machine may not be able to restore a test framework).
// Exit code is the number of failures.
int failures = 0, passed = 0;
void Check(string name, bool ok, string? detail = null)
{
    if (ok) { passed++; Console.WriteLine($"  ok   {name}"); }
    else { failures++; Console.WriteLine($"  FAIL {name} {detail}"); }
}

// ---- fakes
var events = new List<string>();
var pad = new ControllerState();
bool connected = true;
var source = new FakeSource(pad, () => connected, events);
var sink = new FakeSink(events);
double now = 0;
MappingEngine NewEngine(Preset p)
{
    events.Clear(); Array.Clear(pad.Buttons); Array.Clear(pad.Axes); Array.Clear(pad.HatX); Array.Clear(pad.HatY);
    var e = new MappingEngine(source, sink); now = 0; e.Start(p, now); return e;
}
void Run(MappingEngine e, double seconds) { for (double t = 0; t < seconds; t += 1.0 / 120) { now += 1.0 / 120; e.Tick(now); } }

Preset OneRow(BindingModel b) { var p = new Preset { Name = "t" }; p.Joysticks.Add(new JoystickMapping { Bindings = { b } }); return p; }
OutputAction KeyOut(int hid) => new() { Type = OutputType.Key, KeyCode = hid };

// ---- JSON compatibility
Console.WriteLine("JSON");
const string macJson = """
{"id":"3F2504E0-4F89-11D3-9A0C-0305E82C3301","name":"Mac preset","tag":"","filename":"x.json","isActive":false,
 "createdAt":780000000.5,"modifiedAt":780000100.25,"notes":"hello","formatVersion":9,"brandNewMacField":{"a":[1,2,3]},
 "touchpadRegions":[],"joysticks":[{"id":"11111111-1111-1111-1111-111111111111","tag":"Pad","isExpanded":true,"inputKind":"controller",
  "futureGroupField":7,
  "bindings":[
   {"id":"22222222-2222-2222-2222-222222222222","input":{"type":"btn","index":0},"outputs":[{"id":"33333333-3333-3333-3333-333333333333","type":"key","keyCode":44}],"note":"Jump","someFutureOption":true},
   {"id":"44444444-4444-4444-4444-444444444444","input":{"type":"axi","index":2,"axisDirection":"-"},"outputs":[{"id":"55555555-5555-5555-5555-555555555555","type":"mou","mouseAxis":0,"mouseDirection":"-","speed":8}],"deadzone":0.15,"sensitivityCurve":"exponential"},
   {"id":"66666666-6666-6666-6666-666666666666","input":{"type":"quantum","index":0},"outputs":[]},
   {"id":"77777777-7777-7777-7777-777777777777","input":{"type":"btn","index":1},"outputs":[{"id":"88888888-8888-8888-8888-888888888888","type":"hologram"}]}
  ]}]}
""";
var preset = PresetJson.Read(macJson)!;
Check("reads name and notes", preset.Name == "Mac preset" && preset.Notes == "hello");
Check("reads Swift date", preset.CreatedAt.Year == 2025, preset.CreatedAt.ToString());
Check("reads 4 rows", preset.Joysticks[0].Bindings.Count == 4);
Check("typed row ok", preset.Joysticks[0].Bindings[0].Outputs[0].KeyCode == 44 && preset.Joysticks[0].Bindings[0].Note == "Jump");
Check("axis row ok", preset.Joysticks[0].Bindings[1].Input.AxisDirection == AxisDirection.Negative && preset.Joysticks[0].Bindings[1].SensitivityCurve == SensitivityCurve.Exponential);
Check("unknown input type kept raw", preset.Joysticks[0].Bindings[2].Raw != null);
Check("unknown output type is kept raw inside its row", preset.Joysticks[0].Bindings[3].Outputs.Count == 1 && preset.Joysticks[0].Bindings[3].Outputs[0].Raw != null);
var rewritten = PresetJson.Write(preset);
using (var doc = JsonDocument.Parse(rewritten))
{
    var root = doc.RootElement;
    Check("unknown preset field survives", root.TryGetProperty("brandNewMacField", out var f) && f.GetProperty("a").GetArrayLength() == 3);
    Check("unknown group field survives", root.GetProperty("joysticks")[0].TryGetProperty("futureGroupField", out _));
    var rows = root.GetProperty("joysticks")[0].GetProperty("bindings");
    Check("unknown row field survives", rows[0].TryGetProperty("someFutureOption", out _));
    Check("unreadable rows written back", rows[2].GetProperty("input").GetProperty("type").GetString() == "quantum" && rows[3].GetProperty("outputs")[0].GetProperty("type").GetString() == "hologram");
    Check("enums written as raw values", rows[1].GetProperty("input").GetProperty("axisDirection").GetString() == "-" && rows[1].GetProperty("outputs")[0].GetProperty("type").GetString() == "mou");
    Check("mouseAxis written as number", rows[1].GetProperty("outputs")[0].GetProperty("mouseAxis").GetInt32() == 0);
    Check("date written as number", root.GetProperty("createdAt").ValueKind == JsonValueKind.Number);
    Check("nulls omitted", !rewritten.Contains("null"));
}
var again = PresetJson.Read(rewritten)!;
Check("second round trip is stable", PresetJson.Write(again) == rewritten);

// ---- key map
Console.WriteLine("Keys");
Check("HID A -> VK A", KeyMap.HidToVk(4) == 0x41);
Check("HID 0 -> VK 0", KeyMap.HidToVk(39) == 0x30);
Check("HID space", KeyMap.HidToVk(44) == 0x20);
Check("HID F12", KeyMap.HidToVk(69) == 0x7B);
Check("Command -> Ctrl by default", KeyMap.HidToVk(227) == KeyMap.VK_LCONTROL);
Check("Command -> Win when asked", KeyMap.HidToVk(227, false) == KeyMap.VK_LWIN);
Check("unknown key has no VK", KeyMap.HidToVk(2000) == null);

// ---- engine
Console.WriteLine("Engine");
{
    var e = NewEngine(OneRow(new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(44) } }));
    Run(e, 0.1); Check("idle sends nothing", events.Count == 0);
    pad.Buttons[0] = 1; Run(e, 0.05);
    Check("press sends key down", events.SequenceEqual(new[] { "key 32 down" }), string.Join(",", events));
    pad.Buttons[0] = 0; Run(e, 0.05);
    Check("release sends key up", events.SequenceEqual(new[] { "key 32 down", "key 32 up" }), string.Join(",", events));
}
{
    var e = NewEngine(OneRow(new BindingModel { Input = InputEvent.Axis(2, AxisDirection.Negative),
        Outputs = { new OutputAction { Type = OutputType.MouseMotion, MouseAxis = MouseAxis.Horizontal, MouseDirection = MouseDirection.Negative, Speed = 6 } } }));
    pad.Axes[2] = -0.1f; Run(e, 0.2); Check("inside deadzone does nothing", events.Count == 0);
    pad.Axes[2] = -0.5f; Run(e, 0.5); Check("push left moves pointer left", sink.MoveX < -100 && sink.MoveY == 0, $"x={sink.MoveX}");
    sink.MoveX = 0; pad.Axes[2] = -0.5f; Run(e, 0.5); int half = sink.MoveX;
    sink.MoveX = 0; pad.Axes[2] = -1f; Run(e, 0.5); int full = sink.MoveX;
    Check("full push is faster than half", full < half, $"half={half} full={full}");
    sink.MoveX = 0; pad.Axes[2] = 1f; Run(e, 0.5); Check("push the other way does nothing for a minus row", sink.MoveX == 0);
}
{
    var e = NewEngine(OneRow(new BindingModel { Input = InputEvent.Button(0), ToggleMode = true, Outputs = { KeyOut(4) } }));
    pad.Buttons[0] = 1; Run(e, 0.05); pad.Buttons[0] = 0; Run(e, 0.05);
    Check("toggle latches down", events.SequenceEqual(new[] { "key 65 down" }), string.Join(",", events));
    pad.Buttons[0] = 1; Run(e, 0.05); pad.Buttons[0] = 0; Run(e, 0.05);
    Check("second press releases", events.Last() == "key 65 up");
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(4) }, HoldOutputs = new() { KeyOut(5) }, HoldThresholdMs = 300 };
    var e = NewEngine(OneRow(b));
    pad.Buttons[0] = 1; Run(e, 0.1); pad.Buttons[0] = 0; Run(e, 0.2);
    Check("quick tap fires the tap output", events.Contains("key 65 down") && events.Contains("key 65 up") && !events.Contains("key 66 down"), string.Join(",", events));
    events.Clear(); pad.Buttons[0] = 1; Run(e, 0.5);
    Check("long hold fires the hold output", events.SequenceEqual(new[] { "key 66 down" }), string.Join(",", events));
    pad.Buttons[0] = 0; Run(e, 0.05); Check("release lets go of it", events.Last() == "key 66 up");
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(4) }, DoubleTapOutputs = new() { KeyOut(5) }, DoubleTapWindowMs = 250 };
    var e = NewEngine(OneRow(b));
    pad.Buttons[0] = 1; Run(e, 0.04); pad.Buttons[0] = 0; Run(e, 0.06); pad.Buttons[0] = 1; Run(e, 0.04); pad.Buttons[0] = 0; Run(e, 0.5);
    Check("double tap fires the double-tap output only", events.Contains("key 66 down") && !events.Contains("key 65 down"), string.Join(",", events));
    events.Clear(); pad.Buttons[0] = 1; Run(e, 0.04); pad.Buttons[0] = 0; Run(e, 0.5);
    Check("single tap fires once the window lapses", events.Contains("key 65 down") && !events.Contains("key 66 down"), string.Join(",", events));
}
{
    var plain = new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(4) } };
    var chord = new BindingModel { Input = InputEvent.Button(0), ModifierInput = InputEvent.Button(4), Outputs = { KeyOut(5) } };
    var p = new Preset(); p.Joysticks.Add(new JoystickMapping { Bindings = { plain, chord } });
    var e = NewEngine(p);
    pad.Buttons[0] = 1; Run(e, 0.05); Check("plain row fires alone", events.Contains("key 65 down") && !events.Contains("key 66 down"));
    pad.Buttons[0] = 0; Run(e, 0.05); events.Clear();
    pad.Buttons[4] = 1; pad.Buttons[0] = 1; Run(e, 0.05);
    Check("chord fires and silences the plain row", events.Contains("key 66 down") && !events.Contains("key 65 down"), string.Join(",", events));
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), TurboEnabled = true, TurboRate = 10, Outputs = { new OutputAction { Type = OutputType.MouseButton, MouseButtonIndex = 0 } } };
    var e = NewEngine(OneRow(b));
    pad.Buttons[0] = 1; Run(e, 1.0);
    int downs = events.Count(x => x == "mouse 0 down");
    Check("turbo clicks about 10 times a second", downs is >= 9 and <= 11, $"downs={downs}");
    pad.Buttons[0] = 0; Run(e, 0.1); Check("turbo ends released", events.Last() == "mouse 0 up");
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), MacroSteps = new()
    {
        new MacroStep { Action = KeyOut(227), EventKind = MacroStepKind.Down, DelayMs = 0 },
        new MacroStep { Action = KeyOut(6), EventKind = MacroStepKind.Tap, DelayMs = 20, HoldMs = 20 },
        new MacroStep { Action = KeyOut(227), EventKind = MacroStepKind.Up, DelayMs = 20 },
    } };
    var e = NewEngine(OneRow(b));
    pad.Buttons[0] = 1; Run(e, 0.05); pad.Buttons[0] = 0; Run(e, 0.3);
    Check("macro plays a Command+C chord as Ctrl+C", events.SequenceEqual(new[] { "key 162 down", "key 67 down", "key 67 up", "key 162 up" }), string.Join(",", events));
}
{
    var b = new BindingModel { Input = new InputEvent { Type = InputType.Hat, Index = 0, HatDirection = HatDirection.Up }, Outputs = { KeyOut(82) } };
    var e = NewEngine(OneRow(b)); pad.HatY[0] = 1; Run(e, 0.05);
    Check("d-pad up sends Up arrow", events.SequenceEqual(new[] { "key 38 down" }), string.Join(",", events));
}
{
    var b = new BindingModel { Input = new InputEvent { Type = InputType.Midi, Index = 60, MidiKind = MIDIInputKind.Note }, Outputs = { KeyOut(4) } };
    var e = NewEngine(OneRow(b));
    e.QueueMidi(new MidiMessage(0x90, 60, 100)); Run(e, 0.05); e.QueueMidi(new MidiMessage(0x80, 60, 0)); Run(e, 0.05);
    Check("MIDI note on and off drive a key", events.SequenceEqual(new[] { "key 65 down", "key 65 up" }), string.Join(",", events));
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), Outputs = { new OutputAction { Type = OutputType.MidiNote, MidiNote = 64, MidiVelocity = 90, MidiChannel = 2 } } };
    var e = NewEngine(OneRow(b)); pad.Buttons[0] = 1; Run(e, 0.05); pad.Buttons[0] = 0; Run(e, 0.05);
    Check("button plays a MIDI note on channel 2", events.SequenceEqual(new[] { "midi 91 64 90", "midi 81 64 0" }), string.Join(",", events));
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(4) } };
    var e = NewEngine(OneRow(b)); pad.Buttons[0] = 1; Run(e, 0.05);
    e.Stop(); Check("stopping releases held keys", events.Last() == "key 65 up", string.Join(",", events));
}
{
    var b = new BindingModel { Input = InputEvent.Button(0), Outputs = { new OutputAction { Type = OutputType.AppAction, AppActionKind = AppActionKind.EmergencyStop } } };
    var held = new BindingModel { Input = InputEvent.Button(1), Outputs = { KeyOut(4) } };
    var p = new Preset(); p.Joysticks.Add(new JoystickMapping { Bindings = { held, b } });
    var e = NewEngine(p); pad.Buttons[1] = 1; Run(e, 0.05); pad.Buttons[0] = 1; Run(e, 0.05);
    Check("emergency stop releases everything", events.Last() == "key 65 up", string.Join(",", events));
}
{
    var b = new BindingModel { Input = new InputEvent { Type = InputType.TouchpadGesture, Index = 0 }, Outputs = { KeyOut(4) } };
    var e = NewEngine(OneRow(b));
    Check("Mac-only inputs are reported, not crashed on", e.UnsupportedRows.Count == 1);
}
{
    connected = false; var e = NewEngine(OneRow(new BindingModel { Input = InputEvent.Button(0), Outputs = { KeyOut(4) } }));
    Run(e, 0.1); Check("no controller connected is fine", events.Count == 0); connected = true;
}

Console.WriteLine($"\n{passed} passed, {failures} failed");
return failures;

sealed class FakeSource : IControllerSource
{
    private readonly ControllerState _s; private readonly Func<bool> _c; private readonly List<string> _log;
    public FakeSource(ControllerState s, Func<bool> c, List<string> log) { _s = s; _c = c; _log = log; }
    public int SlotCount => 1;
    public ControllerState? Read(int slot) => _c() ? _s : null;
    public string? DeviceName(int slot) => "fake";
    public void Rumble(int slot, float i, int ms) => _log.Add($"rumble {i}");
}

sealed class FakeSink : IOutputSink
{
    private readonly List<string> _log; public int MoveX, MoveY;
    public FakeSink(List<string> log) => _log = log;
    public void Key(int vk, bool down) => _log.Add($"key {vk} {(down ? "down" : "up")}");
    public void MouseButton(int b, bool down) => _log.Add($"mouse {b} {(down ? "down" : "up")}");
    public void MouseMove(int dx, int dy) { MoveX += dx; MoveY += dy; }
    public void MouseMoveTo(int x, int y) => _log.Add($"moveto {x},{y}");
    public void CenterPointer() => _log.Add("center");
    public void Wheel(int v, int h) => _log.Add($"wheel {v},{h}");
    public void TypeText(string t) => _log.Add($"type {t}");
    public bool SystemAction(SystemActionKind k, string? p) { _log.Add($"sys {k}"); return true; }
    public void Midi(MidiMessage m) => _log.Add($"midi {m.Status:X} {m.Data1} {m.Data2}".Replace("X", ""));
}
