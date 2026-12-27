using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class GetMovieDirectorsEndpoint(IMovieQueries queries) : Endpoint<GetMovieDirectorsRequest, List<NamedResponse>>
{
    public override void Configure()
    {
        Get("movies/{MovieId}/directors");
        Policies("Movies.Read");
        Description(b => b.ProducesProblem(404));
        Summary(s => s.Summary = "Get movie directors");
    }

    public override async Task HandleAsync(GetMovieDirectorsRequest req, CancellationToken ct)
    {
        await Send.OkAsync(await queries.DirectorsAsync(req.MovieId, ct), ct);
    }
}