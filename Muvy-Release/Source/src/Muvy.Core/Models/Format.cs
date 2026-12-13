using System.Globalization;

namespace Muvy.Core.Models;

public static class Format
{
    public static string Duration(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", ts.Minutes, ts.Seconds);
    }

    public static string LongDuration(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return string.Format(CultureInfo.InvariantCulture, "{0} hr {1} min", (int)ts.TotalHours, ts.Minutes);
        return string.Format(CultureInfo.InvariantCulture, "{0} min {1} sec", ts.Minutes, ts.Seconds);
    }

    public static string FileSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return string.Format(CultureInfo.InvariantCulture, unit == 0 ? "{0:0} {1}" : "{0:0.0} {1}", value, units[unit]);
    }

    public static string Count(int count, string singular, string? plural = null)
        => count == 1 ? $"1 {singular}" : $"{count} {plural ?? singular + "s"}";
}
