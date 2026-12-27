using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class GetMovieEndpoint(IMovieQueries queries) : Endpoint<GetMovieRequest, MovieDetails>
{
    public override void Configure()
    {
        Get("movies/{MovieId}");
        Policies("Movies.Read");
        Description(b => b.ProducesProblem(404));
        Summary(s =>
        {
            s.Summary = "Get movie and current ETag";
            s.ResponseHeaders.Add(new ResponseHeader(200, "ETag"));
        });
    }

    public override async Task HandleAsync(GetMovieRequest req, CancellationToken ct)
    {
        var movie = await queries.GetAsync(req.MovieId, ct);
        HttpContext.Response.Headers.ETag = movie.ETag;
        await Send.OkAsync(movie.Details, ct);
    }
}