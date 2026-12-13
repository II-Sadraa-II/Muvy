using Microsoft.Data.Sqlite;
using Muvy.Core.Models;

namespace Muvy.Data;

public sealed class MusicFolderStore
{
    private readonly MuvyDatabase _db;

    public MusicFolderStore(MuvyDatabase db) => _db = db;

    public List<string> GetAll()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Path FROM MusicFolders ORDER BY AddedUtc;";
        using var reader = command.ExecuteReader();
        var list = new List<string>();
        while (reader.Read()) list.Add(reader.GetString(0));
        return list;
    }

    public void Add(string path)
    {
        var normalized = System.IO.Path.GetFullPath(path);
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO MusicFolders (Path,AddedUtc) VALUES ($path,$now) ON CONFLICT(Path) DO NOTHING;";
        command.Parameters.AddWithValue("$path", normalized);
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    public void Remove(string path)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM MusicFolders WHERE Path=$path COLLATE NOCASE;";
        command.Parameters.AddWithValue("$path", path);
        command.ExecuteNonQuery();
    }
}
