using System.IO;
using Microsoft.Data.Sqlite;

namespace Muvy.Data;

/// <summary>Owns the SQLite database file, schema migrations and backup support.</summary>
public sealed class MuvyDatabase
{
    public const int SchemaVersion = 1;

    public MuvyDatabase(string? dataDirectory = null)
    {
        DataDirectory = dataDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Muvy");
        Directory.CreateDirectory(DataDirectory);
        ArtworkDirectory = Path.Combine(DataDirectory, "artwork");
        Directory.CreateDirectory(ArtworkDirectory);
        PlaylistArtworkDirectory = Path.Combine(DataDirectory, "playlist-artwork");
        Directory.CreateDirectory(PlaylistArtworkDirectory);
        DatabasePath = Path.Combine(DataDirectory, "muvy.db");
    }

    public string DataDirectory { get; }
    public string DatabasePath { get; }
    public string ArtworkDirectory { get; }
    public string PlaylistArtworkDirectory { get; }

    private string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
        Pooling = true,
        DefaultTimeout = 10
    }.ToString();

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=8000; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            command.ExecuteNonQuery();
        }
        return connection;
    }

    public void Initialize()
    {
        using var connection = Open();
        int version;
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA user_version;";
            version = Convert.ToInt32(check.ExecuteScalar() ?? 0);
        }

        if (version < 1)
        {
            using var tx = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = tx;
            command.CommandText = SchemaV1;
            command.ExecuteNonQuery();
            command.CommandText = $"PRAGMA user_version={SchemaVersion};";
            command.ExecuteNonQuery();
            tx.Commit();
        }
        else if (version > SchemaVersion)
        {
            throw new InvalidOperationException(
                $"The library database was made by a newer Muvy version (schema {version}). Please update Muvy.");
        }
    }

    /// <summary>Creates a consistent copy of the database. Returns the target path.</summary>
    public string Backup(string targetPath)
    {
        var directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        if (File.Exists(targetPath)) File.Delete(targetPath);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"VACUUM INTO '{targetPath.Replace("'", "''")}';";
        command.ExecuteNonQuery();
        return targetPath;
    }

    /// <summary>Replaces the current database with a backup copy. The app should restart afterwards.</summary>
    public void Restore(string sourcePath)
    {
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("Backup file not found.", sourcePath);
        SqliteConnection.ClearAllPools();
        var wal = DatabasePath + "-wal";
        var shm = DatabasePath + "-shm";
        if (File.Exists(wal)) File.Delete(wal);
        if (File.Exists(shm)) File.Delete(shm);
        File.Copy(sourcePath, DatabasePath, true);
        Initialize();
    }

    public long GetFileSize()
    {
        try { return new FileInfo(DatabasePath).Exists ? new FileInfo(DatabasePath).Length : 0; }
        catch { return 0; }
    }

    private const string SchemaV1 = """
        CREATE TABLE IF NOT EXISTS Songs (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Path TEXT NOT NULL UNIQUE COLLATE NOCASE,
            Title TEXT NOT NULL DEFAULT '',
            Artist TEXT NOT NULL DEFAULT '',
            Album TEXT NOT NULL DEFAULT '',
            AlbumArtist TEXT NOT NULL DEFAULT '',
            Genre TEXT NOT NULL DEFAULT '',
            Year INTEGER NOT NULL DEFAULT 0,
            TrackNumber INTEGER NOT NULL DEFAULT 0,
            DiscNumber INTEGER NOT NULL DEFAULT 0,
            DurationSeconds REAL NOT NULL DEFAULT 0,
            Bitrate INTEGER NOT NULL DEFAULT 0,
            FileSize INTEGER NOT NULL DEFAULT 0,
            SampleRate INTEGER NOT NULL DEFAULT 0,
            Channels INTEGER NOT NULL DEFAULT 0,
            ArtworkKey TEXT NULL,
            DateAdded TEXT NOT NULL,
            LastPlayed TEXT NULL,
            PlayCount INTEGER NOT NULL DEFAULT 0,
            IsMissing INTEGER NOT NULL DEFAULT 0,
            Extension TEXT NOT NULL DEFAULT '',
            Lyrics TEXT NULL,
            FileModifiedUtc TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_Songs_Artist ON Songs(Artist);
        CREATE INDEX IF NOT EXISTS IX_Songs_Album ON Songs(Album);
        CREATE INDEX IF NOT EXISTS IX_Songs_LastPlayed ON Songs(LastPlayed);
        CREATE INDEX IF NOT EXISTS IX_Songs_DateAdded ON Songs(DateAdded);

        CREATE TABLE IF NOT EXISTS MusicFolders (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Path TEXT NOT NULL UNIQUE COLLATE NOCASE,
            AddedUtc TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS Playlists (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Name TEXT NOT NULL,
            CreatedUtc TEXT NOT NULL,
            UpdatedUtc TEXT NOT NULL,
            ArtworkPath TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS PlaylistTracks (
            PlaylistId INTEGER NOT NULL,
            SongId INTEGER NOT NULL,
            Position INTEGER NOT NULL,
            PRIMARY KEY (PlaylistId, Position),
            FOREIGN KEY (PlaylistId) REFERENCES Playlists(Id) ON DELETE CASCADE,
            FOREIGN KEY (SongId) REFERENCES Songs(Id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS IX_PlaylistTracks_Song ON PlaylistTracks(SongId);

        CREATE TABLE IF NOT EXISTS LikedSongs (
            SongId INTEGER PRIMARY KEY,
            LikedUtc TEXT NOT NULL,
            FOREIGN KEY (SongId) REFERENCES Songs(Id) ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS History (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            SongId INTEGER NOT NULL,
            PlayedUtc TEXT NOT NULL,
            FOREIGN KEY (SongId) REFERENCES Songs(Id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS IX_History_Played ON History(PlayedUtc);

        CREATE TABLE IF NOT EXISTS Settings (
            Key TEXT PRIMARY KEY,
            Value TEXT NOT NULL
        );
        """;
}
