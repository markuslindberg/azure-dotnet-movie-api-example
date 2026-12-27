using FastEndpoints;
using MoviesApi.Contracts.Data;

namespace MoviesApi.Contracts.Requests;

/// <summary>Create a movie with a server-assigned identifier.</summary>
public sealed record CreateMovieRequest([property: FromBody] MovieInput Movie);