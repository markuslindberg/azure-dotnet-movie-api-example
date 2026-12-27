namespace MoviesApi.Contracts.Requests;

/// <summary>Filter by genre name and inclusive year range; page size defaults to 50.</summary>
public sealed record GetMoviesRequest(string? Genre, int? YearMin, int? YearMax, int? PageSize, string? Cursor);