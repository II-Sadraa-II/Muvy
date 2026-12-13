namespace Muvy.Core.Models;

public sealed class AlbumGroup
{
    public string Name { get; init; } = "";
    public string Artist { get; init; } = "";
    public int Year { get; init; }
    public string? ArtworkKey { get; set; }
    public List<Song> Songs { get; init; } = new();

    public string Key => $"{Name.ToLowerInvariant()}\u001f{Artist.ToLowerInvariant()}";
    public string DisplayArtist => string.IsNullOrWhiteSpace(Artist) ? "Unknown artist" : Artist;
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Unknown album" : Name;
    public double DurationSeconds => Songs.Sum(s => s.DurationSeconds);
    public string Subtitle => Year > 0 ? $"{DisplayArtist} · {Year}" : DisplayArtist;
}

public sealed class ArtistGroup
{
    public string Name { get; init; } = "";
    public string? ArtworkKey { get; set; }
    public List<Song> Songs { get; init; } = new();
    public List<AlbumGroup> Albums { get; init; } = new();

    public string Key => Name.ToLowerInvariant();
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Unknown artist" : Name;
    public string Subtitle => Format.Count(Albums.Count, "album") + " · " + Format.Count(Songs.Count, "song");
}

public static class LibraryGrouping
{
    public static List<AlbumGroup> BuildAlbums(IEnumerable<Song> songs)
    {
        var albums = new List<AlbumGroup>();
        foreach (var group in songs.GroupBy(s => new
                 {
                     Album = string.IsNullOrWhiteSpace(s.Album) ? "Unknown album" : s.Album,
                     Artist = string.IsNullOrWhiteSpace(s.AlbumArtist)
                         ? (string.IsNullOrWhiteSpace(s.Artist) ? "Unknown artist" : s.Artist)
                         : s.AlbumArtist
                 }))
        {
            var list = group.OrderBy(s => s.DiscNumber).ThenBy(s => s.TrackNumber).ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            var art = list.GroupBy(s => s.ArtworkKey).Where(g => !string.IsNullOrEmpty(g.Key)).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            var album = new AlbumGroup
            {
                Name = group.Key.Album,
                Artist = group.Key.Artist,
                Year = list.FirstOrDefault(s => s.Year > 0)?.Year ?? 0,
                ArtworkKey = art,
                Songs = list
            };
            albums.Add(album);
        }
        return albums.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static List<ArtistGroup> BuildArtists(IEnumerable<Song> songs, IEnumerable<AlbumGroup> albums)
    {
        var artistAlbums = albums.GroupBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.CurrentCultureIgnoreCase);

        var artists = new List<ArtistGroup>();
        foreach (var group in songs.GroupBy(s => string.IsNullOrWhiteSpace(s.Artist) ? "Unknown artist" : s.Artist, StringComparer.CurrentCultureIgnoreCase))
        {
            var list = group.OrderBy(s => s.Album, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.TrackNumber).ToList();
            var alb = artistAlbums.TryGetValue(group.Key, out var found) ? found : new List<AlbumGroup>();
            var art = alb.Select(a => a.ArtworkKey).FirstOrDefault(k => !string.IsNullOrEmpty(k))
                      ?? list.Select(s => s.ArtworkKey).FirstOrDefault(k => !string.IsNullOrEmpty(k));
            artists.Add(new ArtistGroup { Name = group.Key, Songs = list, Albums = alb, ArtworkKey = art });
        }
        return artists.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
