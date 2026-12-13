using System.Text.Json;
using System.Text.Json.Serialization;
using Muvy.Core.Models;
using Muvy.Core.Playback;

namespace Muvy.Data;

public sealed class WindowPlacement
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1280;
    public double Height { get; set; } = 820;
    public bool Maximized { get; set; }
}

public sealed class LastSession
{
    public long? SongId { get; set; }
    public double PositionSeconds { get; set; }
}

/// <summary>Key/value settings, window placement, queue state and last playback position.</summary>
public sealed class SettingsStore
{
    private readonly MuvyDatabase _db;
    private readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public SettingsStore(MuvyDatabase db) => _db = db;

    public string Get(string key, string fallback = "")
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Settings WHERE Key=$key;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string ?? fallback;
    }

    public void Set(string key, string value)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Settings (Key,Value) VALUES ($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    public AppSettings LoadSettings()
    {
        var json = Get("app.settings");
        AppSettings settings;
        if (string.IsNullOrWhiteSpace(json)) settings = new AppSettings();
        else
        {
            try { settings = JsonSerializer.Deserialize<AppSettings>(json, _json) ?? new AppSettings(); }
            catch (JsonException) { settings = new AppSettings(); }
        }
        settings.Normalize();
        return settings;
    }

    public void SaveSettings(AppSettings settings)
    {
        settings.Normalize();
        Set("app.settings", JsonSerializer.Serialize(settings, _json));
    }

    public WindowPlacement LoadWindow() =>
        TryDeserialize<WindowPlacement>("window.placement") ?? new WindowPlacement();

    public void SaveWindow(WindowPlacement placement) =>
        Set("window.placement", JsonSerializer.Serialize(placement, _json));

    public QueueSnapshot? LoadQueue() => TryDeserialize<QueueSnapshot>("player.queue");

    public void SaveQueue(QueueSnapshot snapshot) =>
        Set("player.queue", JsonSerializer.Serialize(snapshot, _json));

    public LastSession LoadLastSession() => TryDeserialize<LastSession>("player.lastSession") ?? new LastSession();

    public void SaveLastSession(LastSession session) =>
        Set("player.lastSession", JsonSerializer.Serialize(session, _json));

    public void ClearQueue() => Set("player.queue", "");

    private T? TryDeserialize<T>(string key) where T : class
    {
        var json = Get(key);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json, _json); }
        catch (JsonException) { return null; }
    }
}
