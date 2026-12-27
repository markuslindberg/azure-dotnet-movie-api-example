using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class GetMoviesEndpoint(IMovieQueries queries) : Endpoint<GetMoviesRequest, MoviePage>
{
    public override void Configure()
    {
        Get("movies");
        Policies("Movies.Read");
        Summary(s => s.Summary = "List movies by year and ID, optionally filtered by genre and inclusive year range");
    }

    public override async Task HandleAsync(GetMoviesRequest req, CancellationToken ct)
    {
        await Send.OkAsync(await queries.ListAsync(req, ct), ct);
    }
}