using Microsoft.Data.Sqlite;
using Muvy.Core.Models;

namespace Muvy.Data;

/// <summary>Playlists, their track ordering and custom artwork.</summary>
public sealed class PlaylistStore
{
    private readonly MuvyDatabase _db;

    public PlaylistStore(MuvyDatabase db) => _db = db;

    public List<Playlist> GetAll()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.Id,p.Name,p.CreatedUtc,p.UpdatedUtc,p.ArtworkPath,
                   COUNT(pt.SongId) AS TrackCount,
                   COALESCE(SUM(s.DurationSeconds),0) AS Duration
            FROM Playlists p
            LEFT JOIN PlaylistTracks pt ON pt.PlaylistId=p.Id
            LEFT JOIN Songs s ON s.Id=pt.SongId
            GROUP BY p.Id ORDER BY p.UpdatedUtc DESC;
            """;
        using var reader = command.ExecuteReader();
        var list = new List<Playlist>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public Playlist? Get(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.Id,p.Name,p.CreatedUtc,p.UpdatedUtc,p.ArtworkPath,
                   COUNT(pt.SongId) AS TrackCount,
                   COALESCE(SUM(s.DurationSeconds),0) AS Duration
            FROM Playlists p
            LEFT JOIN PlaylistTracks pt ON pt.PlaylistId=p.Id
            LEFT JOIN Songs s ON s.Id=pt.SongId
            WHERE p.Id=$id GROUP BY p.Id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public Playlist Create(string name)
    {
        var playlist = new Playlist { Name = string.IsNullOrWhiteSpace(name) ? "New playlist" : name.Trim() };
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Playlists (Name,CreatedUtc,UpdatedUtc) VALUES ($name,$now,$now); SELECT last_insert_rowid();";
        command.Parameters.AddWithValue("$name", playlist.Name);
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        playlist.Id = Convert.ToInt64(command.ExecuteScalar() ?? 0L);
        return playlist;
    }

    public void Rename(long id, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Playlists SET Name=$name, UpdatedUtc=$now WHERE Id=$id;";
        command.Parameters.AddWithValue("$name", name.Trim());
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void SetArtwork(long id, string? artworkPath)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Playlists SET ArtworkPath=$art, UpdatedUtc=$now WHERE Id=$id;";
        command.Parameters.AddWithValue("$art", (object?)artworkPath ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void Touch(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Playlists SET UpdatedUtc=$now WHERE Id=$id;";
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Playlists WHERE Id=$id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public List<Song> GetTracks(long playlistId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.Id,s.Path,s.Title,s.Artist,s.Album,s.AlbumArtist,s.Genre,s.Year,s.TrackNumber,s.DiscNumber,
                   s.DurationSeconds,s.Bitrate,s.FileSize,s.SampleRate,s.Channels,s.ArtworkKey,s.DateAdded,
                   s.LastPlayed,s.PlayCount,s.IsMissing,s.Extension,s.Lyrics,s.FileModifiedUtc
            FROM PlaylistTracks pt JOIN Songs s ON s.Id=pt.SongId
            WHERE pt.PlaylistId=$id ORDER BY pt.Position;
            """;
        command.Parameters.AddWithValue("$id", playlistId);
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(SongStore.Map(reader));
        return list;
    }

    public void AddSongs(long playlistId, IEnumerable<long> songIds)
    {
        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();
        int position;
        using (var max = connection.CreateCommand())
        {
            max.Transaction = tx;
            max.CommandText = "SELECT COALESCE(MAX(Position),-1)+1 FROM PlaylistTracks WHERE PlaylistId=$id;";
            max.Parameters.AddWithValue("$id", playlistId);
            position = Convert.ToInt32(max.ExecuteScalar() ?? 0);
        }
        foreach (var songId in songIds)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO PlaylistTracks (PlaylistId,SongId,Position) VALUES ($id,$song,$pos);";
            insert.Parameters.AddWithValue("$id", playlistId);
            insert.Parameters.AddWithValue("$song", songId);
            insert.Parameters.AddWithValue("$pos", position++);
            insert.ExecuteNonQuery();
        }
        using (var touch = connection.CreateCommand())
        {
            touch.Transaction = tx;
            touch.CommandText = "UPDATE Playlists SET UpdatedUtc=$now WHERE Id=$id;";
            touch.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
            touch.Parameters.AddWithValue("$id", playlistId);
            touch.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void RemoveAt(long playlistId, int position)
    {
        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "DELETE FROM PlaylistTracks WHERE PlaylistId=$id AND Position=$pos;";
            command.Parameters.AddWithValue("$id", playlistId);
            command.Parameters.AddWithValue("$pos", position);
            command.ExecuteNonQuery();
        }
        Reindex(connection, tx, playlistId);
        Touch(connection, tx, playlistId);
        tx.Commit();
    }

    public void RemoveSongFromAll(long songId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM PlaylistTracks WHERE SongId=$id;";
        command.Parameters.AddWithValue("$id", songId);
        command.ExecuteNonQuery();
    }

    public void Move(long playlistId, int from, int to)
    {
        if (from == to) return;
        var tracks = GetTrackIds(playlistId);
        if (from < 0 || from >= tracks.Count || to < 0 || to >= tracks.Count) return;
        var item = tracks[from];
        tracks.RemoveAt(from);
        tracks.Insert(to, item);
        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();
        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = tx;
            delete.CommandText = "DELETE FROM PlaylistTracks WHERE PlaylistId=$id;";
            delete.Parameters.AddWithValue("$id", playlistId);
            delete.ExecuteNonQuery();
        }
        for (int i = 0; i < tracks.Count; i++)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO PlaylistTracks (PlaylistId,SongId,Position) VALUES ($id,$song,$pos);";
            insert.Parameters.AddWithValue("$id", playlistId);
            insert.Parameters.AddWithValue("$song", tracks[i]);
            insert.Parameters.AddWithValue("$pos", i);
            insert.ExecuteNonQuery();
        }
        Touch(connection, tx, playlistId);
        tx.Commit();
    }

    public void Clear(long playlistId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM PlaylistTracks WHERE PlaylistId=$id; UPDATE Playlists SET UpdatedUtc=$now WHERE Id=$id;";
        command.Parameters.AddWithValue("$id", playlistId);
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    public long Duplicate(long playlistId)
    {
        var source = Get(playlistId) ?? throw new InvalidOperationException("Playlist not found.");
        var copy = Create(source.Name + " copy");
        AddSongs(copy.Id, GetTrackIds(playlistId));
        SetArtwork(copy.Id, source.ArtworkPath);
        return copy.Id;
    }

    public List<long> GetTrackIds(long playlistId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SongId FROM PlaylistTracks WHERE PlaylistId=$id ORDER BY Position;";
        command.Parameters.AddWithValue("$id", playlistId);
        using var reader = command.ExecuteReader();
        var ids = new List<long>();
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        return ids;
    }

    private static void Reindex(SqliteConnection connection, SqliteTransaction tx, long playlistId)
    {
        var ids = new List<long>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = "SELECT SongId FROM PlaylistTracks WHERE PlaylistId=$id ORDER BY Position;";
            select.Parameters.AddWithValue("$id", playlistId);
            using var reader = select.ExecuteReader();
            while (reader.Read()) ids.Add(reader.GetInt64(0));
        }
        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = tx;
            delete.CommandText = "DELETE FROM PlaylistTracks WHERE PlaylistId=$id;";
            delete.Parameters.AddWithValue("$id", playlistId);
            delete.ExecuteNonQuery();
        }
        for (int i = 0; i < ids.Count; i++)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO PlaylistTracks (PlaylistId,SongId,Position) VALUES ($id,$song,$pos);";
            insert.Parameters.AddWithValue("$id", playlistId);
            insert.Parameters.AddWithValue("$song", ids[i]);
            insert.Parameters.AddWithValue("$pos", i);
            insert.ExecuteNonQuery();
        }
    }

    private static void Touch(SqliteConnection connection, SqliteTransaction tx, long playlistId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "UPDATE Playlists SET UpdatedUtc=$now WHERE Id=$id;";
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$id", playlistId);
        command.ExecuteNonQuery();
    }

    private static Playlist Map(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        Name = reader.GetString(1),
        CreatedUtc = DateTime.TryParse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind, out var created) ? created : DateTime.UtcNow,
        UpdatedUtc = DateTime.TryParse(reader.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind, out var updated) ? updated : DateTime.UtcNow,
        ArtworkPath = reader.IsDBNull(4) ? null : reader.GetString(4),
        TrackCount = Convert.ToInt32(reader.GetInt64(5)),
        DurationSeconds = reader.IsDBNull(6) ? 0 : reader.GetDouble(6)
    };
}
