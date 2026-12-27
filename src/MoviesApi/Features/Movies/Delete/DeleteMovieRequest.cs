namespace MoviesApi.Contracts.Requests;

/// <summary>Delete the movie subject to its current ETag.</summary>
public sealed record DeleteMovieRequest(Ulid MovieId,
    [property: FastEndpoints.FromHeader("If-Match", false)] string? IfMatch);