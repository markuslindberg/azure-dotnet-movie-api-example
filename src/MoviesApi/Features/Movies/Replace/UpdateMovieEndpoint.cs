using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class UpdateMovieEndpoint(IMovieCommands commands) : Endpoint<UpdateMovieRequest, MovieDetails>
{
    public override void Configure()
    {
        Put("movies/{MovieId}");
        Policies("Movies.Write");
        Description(b => b.ProducesProblem(404).ProducesProblem(409).ProducesProblem(412).ProducesProblem(428));
        Summary(s =>
        {
            s.Summary = "Replace a movie and all links using If-Match";
            s.ResponseHeaders.Add(new ResponseHeader(200, "ETag"));
        });
    }

    public override async Task HandleAsync(UpdateMovieRequest req, CancellationToken ct)
    {
        var version = MovieException.RequireVersion(HttpContext.Request.Headers.IfMatch);
        var movie = await commands.ReplaceAsync(req.MovieId, req.Movie, version, ct);
        HttpContext.Response.Headers.ETag = movie.ETag;
        await Send.OkAsync(movie.Details, ct);
    }
}