using FastEndpoints;
using MoviesApi.Contracts.Data;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class CreateMovieEndpoint(IMovieCommands commands) : Endpoint<CreateMovieRequest, MovieDetails>
{
    public override void Configure()
    {
        Post("movies");
        Policies("Movies.Write");
        Description(b => b
            .Produces<MovieDetails>(201).ProducesProblem(409)
            .ClearDefaultProduces(200));
        Summary(s =>
        {
            s.Summary = "Create movie";
            s.ResponseHeaders.Add(new ResponseHeader(201, "Location"));
            s.ResponseHeaders.Add(new ResponseHeader(201, "ETag"));
        });
    }

    public override async Task HandleAsync(CreateMovieRequest req, CancellationToken ct)
    {
        var movie = await commands.CreateAsync(req.Movie, ct);
        HttpContext.Response.Headers.ETag = movie.ETag;
        await Send.CreatedAtAsync<GetMovieEndpoint>(
            new { movieId = movie.Details.MovieId }, movie.Details, null, null, generateAbsoluteUrl: false, ct);
    }
}