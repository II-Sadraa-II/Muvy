using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Muvy.Core.Models;
using Muvy.Data;

namespace Muvy.App.Dialogs;

public partial class EqualizerDialog : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly Slider[] _sliders = new Slider[10];
    private readonly TextBlock[] _labels = new TextBlock[10];
    private readonly Dictionary<string, double[]> _profiles;
    private bool _loading;

    public EqualizerDialog(AppSettings settings, SettingsStore store)
    {
        InitializeComponent();
        _settings = settings;
        _store = store;
        _profiles = LoadProfiles(store);
        BuildBands();
        LoadPresets(settings.EqualizerPreset);
        EnableBox.IsChecked = settings.EqualizerEnabled;
        for (int i = 0; i < 10; i++) _sliders[i].Value = i < settings.EqualizerGains.Length ? settings.EqualizerGains[i] : 0;
    }

    public double[] Gains { get; private set; } = new double[10];
    public bool Enabled { get; private set; }
    public string PresetName { get; private set; } = "Flat";

    private void BuildBands()
    {
        for (int i = 0; i < 10; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

            var label = new TextBlock
            {
                Text = Equalizer.Labels[i] + (i == 0 ? " Hz" : ""),
                Style = (Style)FindResource("CaptionText"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var slider = new Slider
            {
                Minimum = Equalizer.MinGain,
                Maximum = Equalizer.MaxGain,
                TickFrequency = 1,
                IsSnapToTickEnabled = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            int bandIndex = i;
            slider.ValueChanged += (_, _) =>
            {
                if (_labels[bandIndex] is not null) _labels[bandIndex].Text = $"{slider.Value:+0.0;-0.0;0.0} dB";
                if (!_loading) PresetCombo.SelectedItem = "Custom";
            };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            _sliders[i] = slider;

            var valueLabel = new TextBlock
            {
                Style = (Style)FindResource("CaptionText"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Text = "0.0 dB"
            };
            Grid.SetColumn(valueLabel, 2);
            row.Children.Add(valueLabel);
            _labels[i] = valueLabel;

            BandsPanel.Children.Add(row);
        }
    }

    private void LoadPresets(string selected)
    {
        _loading = true;
        var names = Equalizer.Presets.Select(p => p.Name).ToList();
        names.AddRange(_profiles.Keys.Where(k => !names.Contains(k)));
        names.Add("Custom");
        PresetCombo.ItemsSource = names;
        PresetCombo.SelectedItem = names.Contains(selected) ? selected : "Flat";
        _loading = false;
        if (PresetCombo.SelectedItem is string name) ApplyPreset(name, updateSelection: false);
    }

    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PresetCombo.SelectedItem is not string name) return;
        ApplyPreset(name, updateSelection: false);
    }

    private void ApplyPreset(string name, bool updateSelection)
    {
        var gains = Equalizer.GetPresetGains(name);
        if (_profiles.TryGetValue(name, out var custom)) gains = custom;
        if (name == "Custom") return;
        _loading = true;
        for (int i = 0; i < 10; i++) _sliders[i].Value = Math.Clamp(i < gains.Length ? gains[i] : 0, Equalizer.MinGain, Equalizer.MaxGain);
        _loading = false;
        if (updateSelection) PresetCombo.SelectedItem = name;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Enter a profile name first.", "Muvy", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _profiles[name] = _sliders.Select(s => Math.Round(s.Value, 1)).ToArray();
        _store.Set("eq.profiles", JsonSerializer.Serialize(_profiles));
        var names = Equalizer.Presets.Select(p => p.Name).ToList();
        names.AddRange(_profiles.Keys.Where(k => !names.Contains(k)));
        names.Add("Custom");
        _loading = true;
        PresetCombo.ItemsSource = names;
        PresetCombo.SelectedItem = name;
        _loading = false;
        ProfileNameBox.Text = "";
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        foreach (var slider in _sliders) slider.Value = 0;
        _loading = false;
        PresetCombo.SelectedItem = "Flat";
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Gains = _sliders.Select(s => Math.Round(s.Value, 1)).ToArray();
        Enabled = EnableBox.IsChecked == true;
        PresetName = PresetCombo.SelectedItem as string ?? "Custom";
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static Dictionary<string, double[]> LoadProfiles(SettingsStore store)
    {
        try
        {
            var json = store.Get("eq.profiles");
            return string.IsNullOrWhiteSpace(json)
                ? new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, double[]>(JsonSerializer.Deserialize<Dictionary<string, double[]>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch { return new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); }
    }
}
