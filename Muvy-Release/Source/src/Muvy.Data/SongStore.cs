using Microsoft.Data.Sqlite;
using Muvy.Core.Models;

namespace Muvy.Data;

/// <summary>Reads and writes song records, likes and listening history.</summary>
public sealed class SongStore
{
    private readonly MuvyDatabase _db;

    public SongStore(MuvyDatabase db) => _db = db;

    private const string Columns = "Id,Path,Title,Artist,Album,AlbumArtist,Genre,Year,TrackNumber,DiscNumber,DurationSeconds,Bitrate,FileSize,SampleRate,Channels,ArtworkKey,DateAdded,LastPlayed,PlayCount,IsMissing,Extension,Lyrics,FileModifiedUtc";

    public long Upsert(Song song)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO Songs (Path,Title,Artist,Album,AlbumArtist,Genre,Year,TrackNumber,DiscNumber,DurationSeconds,Bitrate,FileSize,SampleRate,Channels,ArtworkKey,DateAdded,LastPlayed,PlayCount,IsMissing,Extension,Lyrics,FileModifiedUtc)
            VALUES ($path,$title,$artist,$album,$albumArtist,$genre,$year,$track,$disc,$duration,$bitrate,$size,$sampleRate,$channels,$artwork,$dateAdded,$lastPlayed,$playCount,$missing,$extension,$lyrics,$modified)
            ON CONFLICT(Path) DO UPDATE SET
                Title=excluded.Title, Artist=excluded.Artist, Album=excluded.Album, AlbumArtist=excluded.AlbumArtist,
                Genre=excluded.Genre, Year=excluded.Year, TrackNumber=excluded.TrackNumber, DiscNumber=excluded.DiscNumber,
                DurationSeconds=excluded.DurationSeconds, Bitrate=excluded.Bitrate, FileSize=excluded.FileSize,
                SampleRate=excluded.SampleRate, Channels=excluded.Channels, ArtworkKey=excluded.ArtworkKey,
                IsMissing=0, Extension=excluded.Extension, FileModifiedUtc=excluded.FileModifiedUtc
            RETURNING Id;
            """;
        AddSongParameters(command, song);
        song.Id = Convert.ToInt64(command.ExecuteScalar() ?? 0L);
        return song.Id;
    }

    public void UpdateMetadata(Song song)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Songs SET Title=$title, Artist=$artist, Album=$album, AlbumArtist=$albumArtist, Genre=$genre,
                Year=$year, TrackNumber=$track, DiscNumber=$disc, ArtworkKey=$artwork, Lyrics=$lyrics
            WHERE Id=$id;
            """;
        command.Parameters.AddWithValue("$id", song.Id);
        command.Parameters.AddWithValue("$title", song.Title);
        command.Parameters.AddWithValue("$artist", song.Artist);
        command.Parameters.AddWithValue("$album", song.Album);
        command.Parameters.AddWithValue("$albumArtist", song.AlbumArtist);
        command.Parameters.AddWithValue("$genre", song.Genre);
        command.Parameters.AddWithValue("$year", song.Year);
        command.Parameters.AddWithValue("$track", song.TrackNumber);
        command.Parameters.AddWithValue("$disc", song.DiscNumber);
        command.Parameters.AddWithValue("$artwork", (object?)song.ArtworkKey ?? DBNull.Value);
        command.Parameters.AddWithValue("$lyrics", (object?)song.Lyrics ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public void SaveLyrics(long songId, string? lyrics)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Songs SET Lyrics=$lyrics WHERE Id=$id;";
        command.Parameters.AddWithValue("$lyrics", (object?)lyrics ?? DBNull.Value);
        command.Parameters.AddWithValue("$id", songId);
        command.ExecuteNonQuery();
    }

    public void SetArtwork(long songId, string? key)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Songs SET ArtworkKey=$artwork WHERE Id=$id;";
        command.Parameters.AddWithValue("$artwork", (object?)key ?? DBNull.Value);
        command.Parameters.AddWithValue("$id", songId);
        command.ExecuteNonQuery();
    }

    public List<Song> GetAll()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs;";
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public Song? GetById(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE Id=$id;";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public List<Song> GetByIds(IEnumerable<long> ids)
    {
        var lookup = new Dictionary<long, Song>();
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return new List<Song>();
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE Id IN ({string.Join(",", idList.Select((_, i) => "$p" + i))});";
        for (int i = 0; i < idList.Count; i++) command.Parameters.AddWithValue("$p" + i, idList[i]);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var song = Map(reader);
            lookup[song.Id] = song;
        }
        return idList.Select(id => lookup.GetValueOrDefault(id)).Where(s => s is not null).Cast<Song>().ToList();
    }

    public List<Song> GetUnderFolder(string folder)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        var prefix = folder.TrimEnd('\\', '/') + "%";
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE Path LIKE $prefix;";
        command.Parameters.AddWithValue("$prefix", prefix);
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public void MarkMissing(IEnumerable<long> ids, bool missing)
    {
        var list = ids.ToList();
        if (list.Count == 0) return;
        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = $"UPDATE Songs SET IsMissing=$missing WHERE Id IN ({string.Join(",", list.Select((_, i) => "$p" + i))});";
        command.Parameters.AddWithValue("$missing", missing ? 1 : 0);
        for (int i = 0; i < list.Count; i++) command.Parameters.AddWithValue("$p" + i, list[i]);
        command.ExecuteNonQuery();
        tx.Commit();
    }

    public void Delete(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Songs WHERE Id=$id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void RecordPlay(long songId, DateTime utc)
    {
        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "UPDATE Songs SET LastPlayed=$when, PlayCount=PlayCount+1 WHERE Id=$id;";
            command.Parameters.AddWithValue("$when", utc.ToString("o"));
            command.Parameters.AddWithValue("$id", songId);
            command.ExecuteNonQuery();
        }
        using (var history = connection.CreateCommand())
        {
            history.Transaction = tx;
            history.CommandText = "INSERT INTO History (SongId, PlayedUtc) VALUES ($id,$when);";
            history.Parameters.AddWithValue("$id", songId);
            history.Parameters.AddWithValue("$when", utc.ToString("o"));
            history.ExecuteNonQuery();
        }
        using (var trim = connection.CreateCommand())
        {
            trim.Transaction = tx;
            trim.CommandText = "DELETE FROM History WHERE Id NOT IN (SELECT Id FROM History ORDER BY PlayedUtc DESC LIMIT 5000);";
            trim.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<(Song Song, DateTime PlayedUtc)> GetHistory(int limit = 500)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(",", Columns.Split(',').Select(c => "s." + c))}, h.PlayedUtc AS HistoryPlayed FROM History h JOIN Songs s ON s.Id=h.SongId ORDER BY h.PlayedUtc DESC LIMIT $limit;";
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var list = new List<(Song, DateTime)>();
        while (reader.Read())
        {
            var song = Map(reader);
            var played = DateTime.TryParse(reader["HistoryPlayed"]?.ToString(), null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt : DateTime.UtcNow;
            list.Add((song, played));
        }
        return list;
    }

    public void ClearHistory()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM History; UPDATE Songs SET PlayCount=0, LastPlayed=NULL;";
        command.ExecuteNonQuery();
    }

    public List<Song> GetRecentlyPlayed(int limit = 20)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE LastPlayed IS NOT NULL AND IsMissing=0 ORDER BY LastPlayed DESC LIMIT $limit;";
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public List<Song> GetRecentlyAdded(int limit = 20)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE IsMissing=0 ORDER BY DateAdded DESC LIMIT $limit;";
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public List<Song> GetMostPlayed(int limit = 20)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM Songs WHERE PlayCount > 0 AND IsMissing=0 ORDER BY PlayCount DESC, LastPlayed DESC LIMIT $limit;";
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public HashSet<long> GetLikedIds()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SongId FROM LikedSongs;";
        using var reader = command.ExecuteReader();
        var set = new HashSet<long>();
        while (reader.Read()) set.Add(reader.GetInt64(0));
        return set;
    }

    public List<Song> GetLikedSongs()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(",", Columns.Split(',').Select(c => "s." + c))} FROM Songs s JOIN LikedSongs l ON l.SongId=s.Id WHERE s.IsMissing=0 ORDER BY l.LikedUtc DESC;";
        using var reader = command.ExecuteReader();
        var list = new List<Song>();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public bool ToggleLike(long songId)
    {
        using var connection = _db.Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM LikedSongs WHERE SongId=$id;";
            check.Parameters.AddWithValue("$id", songId);
            if (Convert.ToInt32(check.ExecuteScalar() ?? 0) > 0)
            {
                using var remove = connection.CreateCommand();
                remove.CommandText = "DELETE FROM LikedSongs WHERE SongId=$id;";
                remove.Parameters.AddWithValue("$id", songId);
                remove.ExecuteNonQuery();
                return false;
            }
        }
        using var insert = connection.CreateCommand();
        insert.CommandText = "INSERT INTO LikedSongs (SongId,LikedUtc) VALUES ($id,$when);";
        insert.Parameters.AddWithValue("$id", songId);
        insert.Parameters.AddWithValue("$when", DateTime.UtcNow.ToString("o"));
        insert.ExecuteNonQuery();
        return true;
    }

    public bool IsLiked(long songId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM LikedSongs WHERE SongId=$id;";
        command.Parameters.AddWithValue("$id", songId);
        return Convert.ToInt32(command.ExecuteScalar() ?? 0) > 0;
    }

    public int CountMissing()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Songs WHERE IsMissing=1;";
        return Convert.ToInt32(command.ExecuteScalar() ?? 0);
    }

    public int Count()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Songs WHERE IsMissing=0;";
        return Convert.ToInt32(command.ExecuteScalar() ?? 0);
    }

    private static void AddSongParameters(SqliteCommand command, Song song)
    {
        command.Parameters.AddWithValue("$path", song.Path);
        command.Parameters.AddWithValue("$title", song.Title ?? "");
        command.Parameters.AddWithValue("$artist", song.Artist ?? "");
        command.Parameters.AddWithValue("$album", song.Album ?? "");
        command.Parameters.AddWithValue("$albumArtist", song.AlbumArtist ?? "");
        command.Parameters.AddWithValue("$genre", song.Genre ?? "");
        command.Parameters.AddWithValue("$year", song.Year);
        command.Parameters.AddWithValue("$track", song.TrackNumber);
        command.Parameters.AddWithValue("$disc", song.DiscNumber);
        command.Parameters.AddWithValue("$duration", song.DurationSeconds);
        command.Parameters.AddWithValue("$bitrate", song.Bitrate);
        command.Parameters.AddWithValue("$size", song.FileSize);
        command.Parameters.AddWithValue("$sampleRate", song.SampleRate);
        command.Parameters.AddWithValue("$channels", song.Channels);
        command.Parameters.AddWithValue("$artwork", (object?)song.ArtworkKey ?? DBNull.Value);
        command.Parameters.AddWithValue("$dateAdded", song.DateAdded.ToString("o"));
        command.Parameters.AddWithValue("$lastPlayed", song.LastPlayed?.ToString("o") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$playCount", song.PlayCount);
        command.Parameters.AddWithValue("$missing", song.IsMissing ? 1 : 0);
        command.Parameters.AddWithValue("$extension", song.Extension ?? "");
        command.Parameters.AddWithValue("$lyrics", (object?)song.Lyrics ?? DBNull.Value);
        command.Parameters.AddWithValue("$modified", song.FileModifiedUtc?.ToString("o") ?? (object)DBNull.Value);
    }

    public static Song Map(SqliteDataReader reader)
    {
        static string Str(SqliteDataReader r, string name) => r[name] is DBNull ? "" : Convert.ToString(r[name]) ?? "";
        static DateTime? Date(SqliteDataReader r, string name) =>
            r[name] is DBNull ? null : DateTime.TryParse(Convert.ToString(r[name]), null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt : null;

        return new Song
        {
            Id = Convert.ToInt64(reader["Id"]),
            Path = Str(reader, "Path"),
            Title = Str(reader, "Title"),
            Artist = Str(reader, "Artist"),
            Album = Str(reader, "Album"),
            AlbumArtist = Str(reader, "AlbumArtist"),
            Genre = Str(reader, "Genre"),
            Year = Convert.ToInt32(reader["Year"]),
            TrackNumber = Convert.ToInt32(reader["TrackNumber"]),
            DiscNumber = Convert.ToInt32(reader["DiscNumber"]),
            DurationSeconds = Convert.ToDouble(reader["DurationSeconds"]),
            Bitrate = Convert.ToInt32(reader["Bitrate"]),
            FileSize = Convert.ToInt64(reader["FileSize"]),
            SampleRate = Convert.ToInt32(reader["SampleRate"]),
            Channels = Convert.ToInt32(reader["Channels"]),
            ArtworkKey = reader["ArtworkKey"] is DBNull ? null : Convert.ToString(reader["ArtworkKey"]),
            DateAdded = Date(reader, "DateAdded") ?? DateTime.UtcNow,
            LastPlayed = Date(reader, "LastPlayed"),
            PlayCount = Convert.ToInt32(reader["PlayCount"]),
            IsMissing = Convert.ToInt32(reader["IsMissing"]) != 0,
            Extension = Str(reader, "Extension"),
            Lyrics = reader["Lyrics"] is DBNull ? null : Convert.ToString(reader["Lyrics"]),
            FileModifiedUtc = Date(reader, "FileModifiedUtc")
        };
    }
}
