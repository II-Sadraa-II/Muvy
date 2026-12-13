namespace Muvy.Core.Models;

public sealed class EqualizerPreset
{
    public string Name { get; init; } = "";
    public double[] Gains { get; init; } = new double[10];
}

public static class Equalizer
{
    public static readonly double[] Frequencies = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public static readonly string[] Labels = { "31", "62", "125", "250", "500", "1K", "2K", "4K", "8K", "16K" };
    public const double MinGain = -12;
    public const double MaxGain = 12;

    public static readonly IReadOnlyList<EqualizerPreset> Presets = new List<EqualizerPreset>
    {
        new() { Name = "Flat", Gains = new double[10] },
        new() { Name = "Acoustic", Gains = new double[] { 4, 3, 2, 1.5, 1, 1.5, 2, 2.5, 3, 2 } },
        new() { Name = "Bass Boost", Gains = new double[] { 9, 7.5, 5.5, 3, 1, 0, 0, 0, 0, 0 } },
        new() { Name = "Classical", Gains = new double[] { 4, 3, 2, 1, -1, -1, 0, 2, 3, 4 } },
        new() { Name = "Electronic", Gains = new double[] { 5, 4.5, 2, 0, -1.5, 1, 0.5, 2, 4.5, 5 } },
        new() { Name = "Hip-Hop", Gains = new double[] { 7, 6, 3.5, 0, -1, -1, 1, 0.5, 3, 4 } },
        new() { Name = "Jazz", Gains = new double[] { 3.5, 2.5, 1.5, 2.5, -1.5, -1.5, 0, 1.5, 3, 4 } },
        new() { Name = "Pop", Gains = new double[] { -1.5, -1, 0, 2, 4, 4, 2, 0, -0.5, -1 } },
        new() { Name = "Rock", Gains = new double[] { 5, 4, 2.5, 0.5, -1, -0.5, 1.5, 3.5, 4.5, 4.5 } },
        new() { Name = "Vocal", Gains = new double[] { -2, -2.5, -1, 1.5, 4, 4.5, 3.5, 1.5, -1, -2 } },
        new() { Name = "Treble Boost", Gains = new double[] { 0, 0, 0, 0, 0, 1, 3, 5, 7, 8 } }
    };

    public static double[] GetPresetGains(string name)
    {
        var preset = Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        return preset is null ? new double[10] : (double[])preset.Gains.Clone();
    }
}
