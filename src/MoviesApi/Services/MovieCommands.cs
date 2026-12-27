using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using MoviesApi.Contracts.Data;
using MoviesApi.Database;
using MoviesApi.Domain;
using MoviesApi.Mappers;

namespace MoviesApi.Services;

public interface IMovieCommands
{
    Task<VersionedMovie> CreateAsync(MovieInput input, CancellationToken ct);
    Task<VersionedMovie> ReplaceAsync(Ulid id, MovieInput input, byte[] version, CancellationToken ct);
    Task DeleteAsync(Ulid id, byte[] version, CancellationToken ct);
}

public sealed class MovieCommands(MoviesDbContext db, ILogger<MovieCommands> logger) : IMovieCommands
{
    private static readonly Meter Meter = new("MoviesApi.Commands");
    private static readonly Counter<long> Commits = Meter.CreateCounter<long>("movies.commits");

    public Task<VersionedMovie> CreateAsync(MovieInput input, CancellationToken ct)
    {
        var movie = new Movie();
        db.Movies.Add(movie);
        return SaveAsync(movie, input, "create", ct);
    }

    public async Task<VersionedMovie> ReplaceAsync(Ulid id, MovieInput input, byte[] version, CancellationToken ct)
    {
        var movie = await LoadAsync(id, version, ct);
        await db.Entry(movie).Collection(x => x.Genres).LoadAsync(ct);
        await db.Entry(movie).Collection(x => x.Directors).LoadAsync(ct);
        await db.Entry(movie).Collection(x => x.Characters).LoadAsync(ct);
        // A relationship-only change must also conditionally update the root rowversion.
        db.Entry(movie).Property(x => x.Title).IsModified = true;
        return await SaveAsync(movie, input, "replace", ct);
    }

    public async Task DeleteAsync(Ulid id, byte[] version, CancellationToken ct)
    {
        db.Movies.Remove(await LoadAsync(id, version, ct));
        await db.SaveChangesAsync(ct);
        RecordCommit("delete", id.ToString());
    }

    private void RecordCommit(string operation, string id)
    {
        Commits.Add(1, new KeyValuePair<string, object?>("operation", operation));
        logger.LogInformation("Committed movie {Operation} for {MovieId}", operation, id);
    }

    private async Task<Movie> LoadAsync(Ulid id, byte[] version, CancellationToken ct)
    {
        var movie = await db.Movies.FindAsync([id.ToString()], ct) ?? throw MovieException.Missing();
        if (!movie.Version.SequenceEqual(version))
            throw MovieException.Stale();
        return movie;
    }

    private async Task<VersionedMovie> SaveAsync(Movie movie, MovieInput input, string operation, CancellationToken ct)
    {
        movie.Title = input.Title.Trim();
        movie.Year = input.Year;
        movie.Runtime = input.Runtime;
        movie.Rating = input.Rating;
        await SetGenresAsync(movie, input.Genres, ct);
        var people = await ResolvePeopleAsync(input.Directors.Concat(input.Characters.Select(x => x.Actor)).ToArray(), ct);
        SetDirectors(movie, input.Directors, people);
        SetCharacters(movie, input.Characters, people);

        // One EF transaction covers the root, inline records, links and removed credits.
        await db.SaveChangesAsync(ct);
        RecordCommit(operation, movie.Id);
        return new VersionedMovie(MovieMapper.ToDetails(movie), movie.Version);
    }

    private async Task SetGenresAsync(Movie movie, GenreInput[] inputs, CancellationToken ct)
    {
        var ids = inputs.Where(x => x.Id.HasValue).Select(x => x.Id!.Value.ToString()).ToArray();
        var names = inputs.Where(x => x.Name != null).Select(x => Genre.Normalize(x.Name!)).ToArray();
        var genres = await db.Genres.Where(g => ids.Contains(g.Id) || names.Contains(g.NormalizedName)).ToListAsync(ct);
        var selected = new HashSet<string>();
        foreach (var (position, input) in inputs.Index())
        {
            Genre genre;
            if (input.Id is { } id)
                genre = genres.SingleOrDefault(g => g.Id == id.ToString()) ?? throw MovieException.Invalid("Unknown genre.");
            else
            {
                var name = Genre.Normalize(input.Name!);
                var existing = genres.SingleOrDefault(g => g.NormalizedName == name);
                genre = existing ?? new Genre { Name = input.Name!.Trim(), NormalizedName = name };
                if (existing == null)
                {
                    db.Genres.Add(genre);
                    genres.Add(genre);
                }
            }
            if (!selected.Add(genre.Id))
                throw MovieException.Invalid("Duplicate genre.");
            var link = movie.Genres.SingleOrDefault(x => x.GenreId == genre.Id);
            if (link == null)
                movie.Genres.Add(new MovieGenre { MovieId = movie.Id, GenreId = genre.Id, Genre = genre, Position = position });
            else
                link.Position = position;
        }
        movie.Genres.RemoveAll(x => !selected.Contains(x.GenreId));
    }

    private async Task<Dictionary<PersonInput, Person>> ResolvePeopleAsync(PersonInput[] inputs, CancellationToken ct)
    {
        var ids = inputs.Where(x => x.Id.HasValue).Select(x => x.Id!.Value.ToString()).Distinct().ToArray();
        var existing = await db.People.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var keys = new Dictionary<string, Person>(StringComparer.Ordinal);
        // Equal names in separate inline objects do not imply the same person.
        var resolved = new Dictionary<PersonInput, Person>(ReferenceEqualityComparer.Instance);
        foreach (var input in inputs.Where(x => x.Ref == null))
        {
            var person = input.Id is { } id
                ? existing.GetValueOrDefault(id.ToString()) ?? throw MovieException.Invalid("Unknown person.")
                : db.People.Add(new Person { Name = input.Name!.Trim() }).Entity;
            if (input.Key != null && !keys.TryAdd(input.Key, person))
                throw MovieException.Invalid("Duplicate person key.");
            resolved[input] = person;
        }
        foreach (var input in inputs.Where(x => x.Ref != null))
            resolved[input] = keys.GetValueOrDefault(input.Ref!) ?? throw MovieException.Invalid("Unknown person key.");
        return resolved;
    }

    private static void SetDirectors(Movie movie, PersonInput[] inputs, Dictionary<PersonInput, Person> people)
    {
        var selected = new HashSet<string>();
        foreach (var (position, input) in inputs.Index())
        {
            var person = people[input];
            if (!selected.Add(person.Id))
                throw MovieException.Invalid("Duplicate director.");
            var link = movie.Directors.SingleOrDefault(x => x.PersonId == person.Id);
            if (link == null)
                movie.Directors.Add(new MovieDirector { MovieId = movie.Id, PersonId = person.Id, Person = person, Position = position });
            else
                link.Position = position;
        }
        movie.Directors.RemoveAll(x => !selected.Contains(x.PersonId));
    }

    private static void SetCharacters(Movie movie, CharacterInput[] inputs, Dictionary<PersonInput, Person> people)
    {
        var old = movie.Characters.ToDictionary(x => x.Id);
        var retained = new HashSet<string>();
        foreach (var (position, input) in inputs.Index())
        {
            CharacterCredit credit;
            if (input.Id is { } id)
                credit = old.GetValueOrDefault(id.ToString()) ?? throw MovieException.Invalid("Unknown credit for this movie.");
            else
            {
                credit = new CharacterCredit { MovieId = movie.Id };
                movie.Characters.Add(credit);
            }
            if (!retained.Add(credit.Id))
                throw MovieException.Invalid("Duplicate credit.");
            credit.Name = input.Name.Trim();
            credit.Role = input.Role.Trim();
            credit.Actor = people[input.Actor];
            credit.Position = position;
        }
        movie.Characters.RemoveAll(x => !retained.Contains(x.Id));
    }
}
