namespace MoviesApi.Contracts.Data;

/// <summary>Complete movie input. Empty lists clear links; omitted lists are invalid.</summary>
public sealed record MovieInput
{
    public required string Title { get; init; }
    public required int Year { get; init; }
    public required int Runtime { get; init; }
    public required double Rating { get; init; }
    public required GenreInput[] Genres { get; init; }
    public required PersonInput[] Directors { get; init; }
    public required CharacterInput[] Characters { get; init; }
}

/// <summary>Supply an existing ID or a genre name.</summary>
public sealed record GenreInput(Ulid? Id, string? Name);

/// <summary>Supply an ID, a new name with optional local key, or a reference to a local key.</summary>
public sealed record PersonInput(Ulid? Id, string? Name, string? Key, string? Ref);

/// <summary>Supply the credit ID only when retaining an existing character.</summary>
public sealed record CharacterInput(string Name, string Role, PersonInput Actor, Ulid? Id);

/// <summary>A shared genre or person.</summary>
public sealed record NamedResponse(string Id, string Name);

/// <summary>A character credit belonging to one movie.</summary>
public sealed record CharacterResponse(string Id, string Name, string Role, NamedResponse Actor);

/// <summary>Full movie including ordered credits and genres.</summary>
public sealed record MovieDetails(string MovieId, string Title, int Year, int Runtime, double Rating,
    List<NamedResponse> Genres, List<NamedResponse> Directors, List<CharacterResponse> Characters);

/// <summary>Read-only list item, not a replacement document.</summary>
public sealed record MovieSummary(string MovieId, string Title, int Year, int Runtime, double Rating);

/// <summary>Movies ordered by year and ID with optional continuation cursor.</summary>
public sealed record MoviePage(List<MovieSummary> Items, string? NextCursor);