using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Database;
using MoviesApi.Domain;

namespace MoviesApi.Services;

public sealed record VersionedMovie(MovieDetails Details, byte[] Version)
{
    public string ETag => $"\"{Convert.ToBase64String(Version)}\"";
}

public interface IMovieQueries
{
    Task<MoviePage> ListAsync(GetMoviesRequest request, CancellationToken ct);
    Task<VersionedMovie> GetAsync(Ulid id, CancellationToken ct);
    Task<List<CharacterResponse>> CharactersAsync(Ulid id, CancellationToken ct);
    Task<List<NamedResponse>> DirectorsAsync(Ulid id, CancellationToken ct);
}

public sealed class MovieQueries(MoviesDbContext db) : IMovieQueries
{
    private sealed record Cursor(int Year, string Id, string? Genre, int? Minimum, int? Maximum);

    public async Task<MoviePage> ListAsync(GetMoviesRequest request, CancellationToken ct)
    {
        var query = db.Movies.AsNoTracking();
        var genre = request.Genre is null ? null : Genre.Normalize(request.Genre);
        if (genre != null)
            query = query.Where(m => m.Genres.Any(g => g.Genre.NormalizedName == genre));
        if (request.YearMin is int min)
            query = query.Where(m => m.Year >= min);
        if (request.YearMax is int max)
            query = query.Where(m => m.Year <= max);
        if (request.Cursor != null)
        {
            var after = Decode(request, genre);
            query = query.Where(m => m.Year > after.Year ||
                (m.Year == after.Year && string.Compare(m.Id, after.Id) > 0));
        }

        int size = request.PageSize ?? 50;
        var items = await query.OrderBy(m => m.Year).ThenBy(m => m.Id).Take(size + 1)
            .Select(m => new MovieSummary(m.Id, m.Title, m.Year, m.Runtime, m.Rating)).ToListAsync(ct);
        if (items.Count <= size)
            return new MoviePage(items, null);

        items.RemoveAt(size);
        var last = items[^1];
        var next = new Cursor(last.Year, last.MovieId, genre, request.YearMin, request.YearMax);
        return new MoviePage(items, WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(next)));
    }

    private static Cursor Decode(GetMoviesRequest request, string? genre)
    {
        const string message = "Invalid cursor for the requested filters.";
        try
        {
            var cursor = JsonSerializer.Deserialize<Cursor>(WebEncoders.Base64UrlDecode(request.Cursor!));
            if (cursor is null || cursor.Year is < 1000 or > 9999 ||
                !Ulid.TryParse(cursor.Id, out var id) || id.ToString() != cursor.Id ||
                cursor.Genre != genre || cursor.Minimum != request.YearMin || cursor.Maximum != request.YearMax)
                throw MovieException.Invalid(message);
            return cursor;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            throw MovieException.Invalid(message);
        }
    }

    public async Task<VersionedMovie> GetAsync(Ulid id, CancellationToken ct)
    {
        // Keep all result sets and the ETag on the same snapshot without a three-way cross product.
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Snapshot, ct);
        var movie = await db.Movies.AsNoTracking().AsSplitQuery().Where(m => m.Id == id.ToString())
            .Select(m => new VersionedMovie(new MovieDetails(m.Id, m.Title, m.Year, m.Runtime, m.Rating,
                m.Genres.OrderBy(g => g.Position).Select(g => new NamedResponse(g.GenreId, g.Genre.Name)).ToList(),
                m.Directors.OrderBy(d => d.Position).Select(d => new NamedResponse(d.PersonId, d.Person.Name)).ToList(),
                m.Characters.OrderBy(c => c.Position).Select(c => new CharacterResponse(c.Id, c.Name, c.Role,
                    new NamedResponse(c.Actor.Id, c.Actor.Name))).ToList()), m.Version))
            .SingleOrDefaultAsync(ct) ?? throw MovieException.Missing();
        await tx.CommitAsync(ct);
        return movie;
    }

    public async Task<List<CharacterResponse>> CharactersAsync(Ulid id, CancellationToken ct) =>
        await db.Movies.AsNoTracking().Where(m => m.Id == id.ToString())
            .Select(m => m.Characters.OrderBy(c => c.Position).Select(c =>
                new CharacterResponse(c.Id, c.Name, c.Role, new NamedResponse(c.Actor.Id, c.Actor.Name))).ToList())
            .SingleOrDefaultAsync(ct) ?? throw MovieException.Missing();

    public async Task<List<NamedResponse>> DirectorsAsync(Ulid id, CancellationToken ct) =>
        await db.Movies.AsNoTracking().Where(m => m.Id == id.ToString())
            .Select(m => m.Directors.OrderBy(d => d.Position).Select(d => new NamedResponse(d.PersonId, d.Person.Name)).ToList())
            .SingleOrDefaultAsync(ct) ?? throw MovieException.Missing();
}
