using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class GetMovieCharactersEndpoint(IMovieQueries queries) : Endpoint<GetMovieCharactersRequest, List<CharacterResponse>>
{
    public override void Configure()
    {
        Get("movies/{MovieId}/characters");
        Policies("Movies.Read");
        Description(b => b.ProducesProblem(404));
        Summary(s => s.Summary = "Get movie characters");
    }

    public override async Task HandleAsync(GetMovieCharactersRequest req, CancellationToken ct)
    {
        await Send.OkAsync(await queries.CharactersAsync(req.MovieId, ct), ct);
    }
}