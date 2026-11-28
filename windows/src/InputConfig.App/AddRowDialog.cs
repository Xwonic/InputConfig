using InputConfig.Core;
using InputConfig.Core.Engine;
using InputConfig.Core.Models;
using InputConfig.Platform.Windows;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace InputConfigApp;

/// <summary>Builds one row: an input (picked from a list, or learned by pressing it on the controller) and an output.</summary>
public sealed class AddRowDialog : ContentDialog
{
    public BindingModel? Result { get; private set; }

    private readonly ComboBox _input = new() { MinWidth = 260 };
    private readonly Button _scan = new() { Content = "Press a control…" };
    private readonly ComboBox _outType = new() { MinWidth = 260 };
    private readonly ComboBox _key = new() { MinWidth = 260 };
    private readonly TextBox _text = new() { PlaceholderText = "Text to type", Visibility = Visibility.Collapsed };
    private readonly ComboBox _mouseButton = new() { MinWidth = 260, Visibility = Visibility.Collapsed };
    private readonly ComboBox _direction = new() { MinWidth = 260, Visibility = Visibility.Collapsed };
    private readonly CheckBox _toggle = new() { Content = "Toggle (press once to hold, again to release)" };
    private readonly CheckBox _turbo = new() { Content = "Turbo (repeat while held)" };

    private readonly List<InputEvent> _inputs = new();
    private readonly List<(int Hid, string Name)> _keys = KeyMap.Pickable().ToList();

    public AddRowDialog()
    {
        Title = "Add row";
        PrimaryButtonText = "Add";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;

        string[] buttons = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Menu", "Guide", "L3", "R3" };
        for (int i = 0; i < buttons.Length; i++) AddInput(InputEvent.Button(i));
        foreach (var d in new[] { HatDirection.Up, HatDirection.Down, HatDirection.Left, HatDirection.Right }) AddInput(InputEvent.Hat(0, d));
        for (int a = 0; a < 4; a++) foreach (var d in new[] { AxisDirection.Negative, AxisDirection.Positive }) AddInput(InputEvent.Axis(a, d));
        AddInput(InputEvent.Axis(4, AxisDirection.Positive)); AddInput(InputEvent.Axis(5, AxisDirection.Positive));
        _input.SelectedIndex = 0;

        foreach (var t in new[] { "Keyboard key", "Mouse button", "Mouse movement", "Scroll", "Type text" }) _outType.Items.Add(t);
        _outType.SelectedIndex = 0;
        foreach (var k in _keys) _key.Items.Add(k.Name);
        _key.SelectedIndex = Math.Max(0, _keys.FindIndex(k => k.Hid == 44));   // Space
        foreach (var m in new[] { "Left click", "Right click", "Middle click", "Back", "Forward" }) _mouseButton.Items.Add(m);
        _mouseButton.SelectedIndex = 0;
        foreach (var d in new[] { "Up", "Down", "Left", "Right" }) _direction.Items.Add(d);
        _direction.SelectedIndex = 0;

        _outType.SelectionChanged += (_, _) => UpdateOutputVisibility();
        _scan.Click += async (_, _) => await ScanAsync();

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = "When this is pressed or moved" });
        panel.Children.Add(_input);
        panel.Children.Add(_scan);
        panel.Children.Add(new TextBlock { Text = "Do this" });
        panel.Children.Add(_outType);
        panel.Children.Add(_key); panel.Children.Add(_mouseButton); panel.Children.Add(_direction); panel.Children.Add(_text);
        panel.Children.Add(_toggle); panel.Children.Add(_turbo);
        Content = panel;

        PrimaryButtonClick += (_, args) => { Result = Build(); if (Result == null) args.Cancel = true; };
    }

    private void AddInput(InputEvent e) { _inputs.Add(e); _input.Items.Add(Describe.Input(e)); }

    private void UpdateOutputVisibility()
    {
        int t = _outType.SelectedIndex;
        _key.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
        _mouseButton.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
        _direction.Visibility = t is 2 or 3 ? Visibility.Visible : Visibility.Collapsed;
        _text.Visibility = t == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Waits up to five seconds for the person to press a button, push a stick or press the D-pad.</summary>
    private async Task ScanAsync()
    {
        _scan.IsEnabled = false; _scan.Content = "Press a control now…";
        var found = await Task.Run(() =>
        {
            var src = new XInputSource();
            var end = Environment.TickCount64 + 5000;
            while (Environment.TickCount64 < end)
            {
                for (int s = 0; s < src.SlotCount; s++)
                {
                    var st = src.Read(s); if (st == null) continue;
                    for (int b = 0; b < 13; b++) if (st.Buttons[b] > 0.6f) return InputEvent.Button(b);
                    if (st.HatY[0] > 0.5f) return InputEvent.Hat(0, HatDirection.Up);
                    if (st.HatY[0] < -0.5f) return InputEvent.Hat(0, HatDirection.Down);
                    if (st.HatX[0] < -0.5f) return InputEvent.Hat(0, HatDirection.Left);
                    if (st.HatX[0] > 0.5f) return InputEvent.Hat(0, HatDirection.Right);
                    for (int a = 0; a < 4; a++) if (Math.Abs(st.Axes[a]) > 0.7f) return InputEvent.Axis(a, st.Axes[a] < 0 ? AxisDirection.Negative : AxisDirection.Positive);
                }
                Thread.Sleep(8);
            }
            return null;
        });
        _scan.IsEnabled = true; _scan.Content = "Press a control…";
        if (found == null) return;
        int idx = _inputs.FindIndex(i => i.Key == found.Key);
        if (idx >= 0) _input.SelectedIndex = idx;
    }

    private BindingModel? Build()
    {
        if (_input.SelectedIndex < 0) return null;
        var input = _inputs[_input.SelectedIndex];
        var row = new BindingModel { Input = new InputEvent { Type = input.Type, Index = input.Index, AxisDirection = input.AxisDirection, HatDirection = input.HatDirection } };
        var o = new OutputAction();
        switch (_outType.SelectedIndex)
        {
            case 0: o.Type = OutputType.Key; o.KeyCode = _keys[Math.Max(0, _key.SelectedIndex)].Hid; break;
            case 1: o.Type = OutputType.MouseButton; o.MouseButtonIndex = Math.Max(0, _mouseButton.SelectedIndex); break;
            case 2: case 3:
                o.Type = _outType.SelectedIndex == 2 ? OutputType.MouseMotion : OutputType.MouseWheel;
                int d = Math.Max(0, _direction.SelectedIndex);   // Up, Down, Left, Right
                o.MouseAxis = d < 2 ? MouseAxis.Vertical : MouseAxis.Horizontal;
                o.MouseDirection = d is 1 or 3 ? MouseDirection.Positive : MouseDirection.Negative;
                o.Speed = 6; break;
            case 4:
                if (string.IsNullOrEmpty(_text.Text)) return null;
                o.Type = OutputType.TypeText; o.Text = _text.Text; break;
        }
        row.Outputs.Add(o);
        if (_toggle.IsChecked == true) row.ToggleMode = true;
        if (_turbo.IsChecked == true) row.TurboEnabled = true;
        return row;
    }
}
