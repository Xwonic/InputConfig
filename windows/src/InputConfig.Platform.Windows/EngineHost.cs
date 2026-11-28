using System.Diagnostics;
using System.Runtime.InteropServices;
using InputConfig.Core.Engine;
using InputConfig.Core.Models;

namespace InputConfig.Platform.Windows;

/// <summary>Runs a <see cref="MappingEngine"/> on its own thread at about 120 Hz, with 1 ms timer resolution.</summary>
public sealed class EngineHost : IDisposable
{
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    public MappingEngine Engine { get; }
    public WindowsOutputSink Sink { get; }
    private readonly MidiInputListener _midiIn;
    private Thread? _thread;
    private volatile bool _stop;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new();
    private bool _midiOpened;

    public EngineHost(IControllerSource? source = null, EngineSettings? settings = null)
    {
        Sink = new WindowsOutputSink();
        Engine = new MappingEngine(source ?? new XInputSource(), Sink, settings);
        _midiIn = new MidiInputListener(m => Engine.QueueMidi(m));
    }

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start(Preset preset, int midiOutputIndex = 0)
    {
        Stop();
        lock (_lock) Engine.Start(preset, _clock.Elapsed.TotalSeconds);
        Sink.OpenMidiOutput(midiOutputIndex);
        if (!_midiOpened) { _midiIn.Open(); _midiOpened = true; }
        _stop = false;
        _thread = new Thread(Loop) { IsBackground = true, Name = "InputConfig engine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _stop = true;
        _thread?.Join(500);
        _thread = null;
        lock (_lock) Engine.Stop();
    }

    private void Loop()
    {
        try { timeBeginPeriod(1); } catch { }
        const double period = 1.0 / 120;
        double next = _clock.Elapsed.TotalSeconds;
        while (!_stop)
        {
            lock (_lock) Engine.Tick(_clock.Elapsed.TotalSeconds);
            next += period;
            double wait = next - _clock.Elapsed.TotalSeconds;
            if (wait > 0) Thread.Sleep((int)Math.Max(1, wait * 1000));
            else next = _clock.Elapsed.TotalSeconds;
        }
        try { timeEndPeriod(1); } catch { }
    }

    public void Dispose() { Stop(); _midiIn.Dispose(); Sink.Dispose(); }
}
