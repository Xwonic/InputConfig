using InputConfig.Core.Json;
using InputConfig.Core.Models;

namespace InputConfig.Core;

/// <summary>Presets are one JSON file each, in the same format the Mac app uses, so a file exported on a Mac opens here.</summary>
public sealed class PresetLibrary
{
    public string Directory { get; }
    public List<Preset> Presets { get; } = new();
    public List<string> Problems { get; } = new();

    public PresetLibrary(string? directory = null)
    {
        Directory = directory ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputConfig", "Presets");
    }

    public void Load()
    {
        Presets.Clear(); Problems.Clear();
        System.IO.Directory.CreateDirectory(Directory);
        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var p = PresetJson.Read(File.ReadAllText(file));
                if (p == null) { Problems.Add($"{System.IO.Path.GetFileName(file)}: empty"); continue; }
                p.Filename = System.IO.Path.GetFileName(file);
                Presets.Add(p);
            }
            catch (Exception e) { Problems.Add($"{System.IO.Path.GetFileName(file)}: {e.Message}"); }
        }
        Presets.Sort((a, b) => (a.SortOrder ?? int.MaxValue).CompareTo(b.SortOrder ?? int.MaxValue) is var c and not 0
            ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    public void Save(Preset p)
    {
        System.IO.Directory.CreateDirectory(Directory);
        if (string.IsNullOrEmpty(p.Filename)) p.Filename = UniqueName(p.Name);
        p.ModifiedAt = DateTime.UtcNow;
        var path = System.IO.Path.Combine(Directory, p.Filename);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, PresetJson.Write(p));
        File.Move(tmp, path, overwrite: true);
        if (!Presets.Contains(p)) Presets.Add(p);
    }

    public Preset Import(string file)
    {
        var p = PresetJson.Read(File.ReadAllText(file)) ?? throw new InvalidDataException("Not a preset file.");
        // A new id and file so importing never overwrites a preset already here; device-specific fields are not carried over.
        p.Id = Guid.NewGuid(); p.Filename = ""; p.IsActive = false;
        Save(p);
        return p;
    }

    public void Export(Preset p, string file) => File.WriteAllText(file, PresetJson.Write(p));

    public void Delete(Preset p)
    {
        if (!string.IsNullOrEmpty(p.Filename)) { var path = System.IO.Path.Combine(Directory, p.Filename); if (File.Exists(path)) File.Delete(path); }
        Presets.Remove(p);
    }

    private string UniqueName(string name)
    {
        var safe = string.Concat(name.Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (safe.Length == 0) safe = "Preset";
        var candidate = safe + ".json"; int n = 2;
        while (File.Exists(System.IO.Path.Combine(Directory, candidate))) candidate = $"{safe} {n++}.json";
        return candidate;
    }

    public static Preset NewPreset(string name = "New preset")
    {
        var p = new Preset { Name = name };
        p.Joysticks.Add(new JoystickMapping { Tag = "Controller 1" });
        return p;
    }
}
