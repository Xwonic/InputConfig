using InputConfig.Core;
using InputConfig.Core.Json;
using InputConfig.Core.Models;
using InputConfig.Platform.Windows;

// inputconfig list                      list the presets in %APPDATA%\InputConfig\Presets
// inputconfig show <name|file>          print a preset's rows
// inputconfig run  <name|file>          run a preset until Ctrl+C
// inputconfig import <file.json>        copy a preset file (for example one exported from the Mac app) into the library
// inputconfig midi                      list MIDI devices

var lib = new PresetLibrary();
lib.Load();
string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";

Preset? Find(string q)
{
    if (File.Exists(q)) return PresetJson.Read(File.ReadAllText(q));
    return lib.Presets.FirstOrDefault(p => p.Name.Equals(q, StringComparison.CurrentCultureIgnoreCase))
        ?? lib.Presets.FirstOrDefault(p => p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase));
}

switch (cmd)
{
    case "list":
        foreach (var p in lib.Presets) Console.WriteLine($"{p.Name}  ({p.Joysticks.Sum(j => j.Bindings.Count)} rows)");
        foreach (var pr in lib.Problems) Console.WriteLine("! " + pr);
        if (lib.Presets.Count == 0) Console.WriteLine($"No presets yet. Put preset .json files in {lib.Directory} or use 'inputconfig import'.");
        break;
    case "show" when args.Length > 1:
    {
        var p = Find(args[1]); if (p == null) { Console.Error.WriteLine("Preset not found."); return 1; }
        Console.WriteLine(p.Name);
        for (int s = 0; s < p.Joysticks.Count; s++)
        {
            Console.WriteLine($" Controller {s + 1}{(string.IsNullOrEmpty(p.Joysticks[s].Tag) ? "" : " – " + p.Joysticks[s].Tag)}");
            foreach (var b in p.Joysticks[s].Bindings) Console.WriteLine("   " + Describe.Binding(b));
        }
        break;
    }
    case "run" when args.Length > 1:
    {
        var p = Find(args[1]); if (p == null) { Console.Error.WriteLine("Preset not found."); return 1; }
        using var host = new EngineHost();
        host.Engine.Log += m => Console.WriteLine("  " + m);
        host.Start(p);
        foreach (var u in host.Engine.UnsupportedRows) Console.WriteLine("  skipped (no Windows equivalent): " + u);
        Console.WriteLine($"Running \"{p.Name}\". Press Ctrl+C to stop.");
        var done = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.Set(); };
        done.Wait();
        break;
    }
    case "import" when args.Length > 1:
        Console.WriteLine("Imported: " + lib.Import(args[1]).Name);
        break;
    case "midi":
        Console.WriteLine("Inputs:  " + string.Join(", ", WinMm.InputNames()));
        Console.WriteLine("Outputs: " + string.Join(", ", WinMm.OutputNames()));
        break;
    default:
        Console.WriteLine("inputconfig list | show <preset> | run <preset> | import <file.json> | midi");
        break;
}
return 0;
