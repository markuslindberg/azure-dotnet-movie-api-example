using FastEndpoints;
using MoviesApi.Contracts.Data;

namespace MoviesApi.Contracts.Requests;

/// <summary>Replace the movie identified by the route, subject to its current ETag.</summary>
public sealed record UpdateMovieRequest(Ulid MovieId, [property: FromBody] MovieInput Movie,
    [property: FromHeader("If-Match", false)] string? IfMatch);