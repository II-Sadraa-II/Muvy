using System.Windows;

namespace Muvy.App.Services;

/// <summary>Central theme resource system. Ten built-in themes, applied instantly.</summary>
public sealed class ThemeService
{
    public static readonly string[] Themes =
    {
        "Midnight", "Aurora", "Pure", "Emerald", "Glass",
        "Crimson Noir", "Arctic Wave", "Royal Gold", "Sunset Ember", "Deep Ocean"
    };

    private ResourceDictionary? _current;

    public string Current { get; private set; } = "Midnight";
    public event Action<string>? ThemeChanged;

    public void Apply(string name)
    {
        if (!Themes.Contains(name)) name = "Midnight";
        var app = Application.Current;
        if (app is null) return;
        // Display names may contain spaces ("Crimson Noir"); theme files omit them.
        var uri = new Uri($"Themes/{name.Replace(" ", "")}.xaml", UriKind.Relative);
        var dictionary = new ResourceDictionary { Source = uri };
        var merged = app.Resources.MergedDictionaries;

        if (_current is not null)
        {
            int index = merged.IndexOf(_current);
            if (index >= 0)
            {
                merged[index] = dictionary;
                _current = dictionary;
                Current = name;
                ThemeChanged?.Invoke(name);
                return;
            }
        }

        int themeIndex = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            var source = merged[i].Source?.OriginalString ?? "";
            if (source.Contains("/Themes/", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("Themes/", StringComparison.OrdinalIgnoreCase))
            {
                themeIndex = i;
                break;
            }
        }
        if (themeIndex >= 0)
        {
            _current = merged[themeIndex];
            merged[themeIndex] = dictionary;
        }
        else
        {
            merged.Insert(1, dictionary);
        }
        _current = dictionary;
        Current = name;
        ThemeChanged?.Invoke(name);
    }
}
