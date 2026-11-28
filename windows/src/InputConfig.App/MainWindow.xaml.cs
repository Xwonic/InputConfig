using System.Collections.ObjectModel;
using InputConfig.Core;
using InputConfig.Core.Engine;
using InputConfig.Core.Models;
using InputConfig.Platform.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace InputConfigApp;

public sealed partial class MainWindow : Window
{
    private readonly PresetLibrary _library = new();
    private readonly EngineHost _host = new();
    private readonly ObservableCollection<string> _presetNames = new();
    private readonly ObservableCollection<string> _rowTexts = new();
    private readonly List<(JoystickMapping Stick, BindingModel Row)> _rows = new();
    private bool _loading;

    private Preset? Current => PresetList.SelectedIndex >= 0 && PresetList.SelectedIndex < _library.Presets.Count
        ? _library.Presets[PresetList.SelectedIndex] : null;

    public MainWindow()
    {
        InitializeComponent();
        Title = "InputConfig";
        PresetList.ItemsSource = _presetNames;
        RowList.ItemsSource = _rowTexts;
        _host.Engine.Log += m => Dispatch(() => Log(m));
        _host.Engine.AppActionRequested += OnAppAction;
        Closed += (_, _) => _host.Dispose();
        _library.Load();
        RefreshPresets();
        foreach (var p in _library.Problems) Log("Could not read " + p);
        if (_library.Presets.Count > 0) PresetList.SelectedIndex = 0;
        else StatusText.Text = "No presets yet. Create one, or import a preset file exported from InputConfig on a Mac.";
    }

    private void Dispatch(Action a) => DispatcherQueue.TryEnqueue(() => a());

    private void Log(string message)
    {
        LogBox.Text = (message + "\n" + LogBox.Text);
    }

    // ------------------------------------------------------------ presets

    private void RefreshPresets(Guid? select = null)
    {
        _loading = true;
        _presetNames.Clear();
        foreach (var p in _library.Presets) _presetNames.Add(p.Name);
        if (select is Guid id) PresetList.SelectedIndex = _library.Presets.FindIndex(p => p.Id == id);
        _loading = false;
    }

    private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        var p = Current;
        _loading = true;
        NameBox.Text = p?.Name ?? "";
        ActiveSwitch.IsOn = p != null && _host.IsRunning && _host.Engine.Preset?.Id == p.Id;
        _loading = false;
        RefreshRows();
    }

    private void RefreshRows()
    {
        _rows.Clear(); _rowTexts.Clear();
        var p = Current;
        if (p == null) { StatusText.Text = ""; return; }
        for (int s = 0; s < p.Joysticks.Count; s++)
            foreach (var b in p.Joysticks[s].Bindings)
            {
                _rows.Add((p.Joysticks[s], b));
                _rowTexts.Add((p.Joysticks.Count > 1 ? $"[{s + 1}] " : "") + Describe.Binding(b));
            }
        StatusText.Text = $"{_rows.Count} rows. Controllers are read through XInput (Xbox controllers, or any pad that Steam Input or DS4Windows presents as one).";
    }

    private void NewPreset_Click(object sender, RoutedEventArgs e)
    {
        var p = PresetLibrary.NewPreset();
        _library.Save(p);
        RefreshPresets(p.Id);
        ShowCurrent();
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add(".json");
        var file = await picker.PickSingleFileAsync();
        if (file == null) return;
        try { var p = _library.Import(file.Path); RefreshPresets(p.Id); ShowCurrent(); Log("Imported " + p.Name); }
        catch (Exception ex) { Log("Import failed: " + ex.Message); }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var p = Current; if (p == null) return;
        var picker = new FileSavePicker { SuggestedFileName = p.Name };
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        picker.FileTypeChoices.Add("InputConfig preset", new List<string> { ".json" });
        var file = await picker.PickSaveFileAsync();
        if (file == null) return;
        try { _library.Export(p, file.Path); Log("Exported to " + file.Path); }
        catch (Exception ex) { Log("Export failed: " + ex.Message); }
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        var p = Current; if (p == null) return;
        if (_host.Engine.Preset?.Id == p.Id) _host.Stop();
        _library.Delete(p);
        RefreshPresets();
        if (_library.Presets.Count > 0) PresetList.SelectedIndex = 0; else ShowCurrent();
    }

    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var p = Current; if (p == null || _loading || p.Name == NameBox.Text) return;
        p.Name = NameBox.Text;
        _library.Save(p);
        var idx = PresetList.SelectedIndex;
        _loading = true; _presetNames[idx] = p.Name; _loading = false;
    }

    // ------------------------------------------------------------ run

    private void ActiveSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var p = Current;
        if (ActiveSwitch.IsOn && p != null) StartPreset(p); else _host.Stop();
    }

    private void StartPreset(Preset p)
    {
        _host.Start(p);
        foreach (var u in _host.Engine.UnsupportedRows) Log("Skipped (no Windows equivalent): " + u);
    }

    private void OnAppAction(object? sender, AppActionEventArgs a) => Dispatch(() =>
    {
        int i = _library.Presets.FindIndex(p => p.Id == _host.Engine.Preset?.Id);
        Preset? target = a.Kind switch
        {
            AppActionKind.NextPreset when _library.Presets.Count > 0 => _library.Presets[(i + 1) % _library.Presets.Count],
            AppActionKind.PreviousPreset when _library.Presets.Count > 0 => _library.Presets[(i - 1 + _library.Presets.Count) % _library.Presets.Count],
            AppActionKind.ActivatePreset => _library.Presets.FirstOrDefault(p => p.Id == a.TargetPresetID),
            _ => null,
        };
        if (a.Kind == AppActionKind.Deactivate) { _host.Stop(); ShowCurrent(); return; }
        if (target == null) return;
        StartPreset(target);
        PresetList.SelectedIndex = _library.Presets.IndexOf(target);
        _loading = true; ActiveSwitch.IsOn = true; _loading = false;
    });

    // ------------------------------------------------------------ rows

    private void RemoveRow_Click(object sender, RoutedEventArgs e)
    {
        var p = Current; int i = RowList.SelectedIndex;
        if (p == null || i < 0 || i >= _rows.Count) return;
        _rows[i].Stick.Bindings.Remove(_rows[i].Row);
        Save(p);
    }

    private async void AddRow_Click(object sender, RoutedEventArgs e)
    {
        var p = Current; if (p == null) return;
        var dlg = new AddRowDialog { XamlRoot = Content.XamlRoot };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary || dlg.Result == null) return;
        if (p.Joysticks.Count == 0) p.Joysticks.Add(new JoystickMapping { Tag = "Controller 1" });
        p.Joysticks[0].Bindings.Add(dlg.Result);
        Save(p);
    }

    private void Save(Preset p)
    {
        _library.Save(p);
        RefreshRows();
        if (_host.IsRunning && _host.Engine.Preset?.Id == p.Id) StartPreset(p);   // pick the change up straight away
    }
}
