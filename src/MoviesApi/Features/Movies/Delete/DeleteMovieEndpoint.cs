using FastEndpoints;
using MoviesApi.Contracts.Requests;
using MoviesApi.Services;

namespace MoviesApi.Endpoints;

public sealed class DeleteMovieEndpoint(IMovieCommands commands) : Endpoint<DeleteMovieRequest>
{
    public override void Configure()
    {
        Delete("movies/{MovieId}");
        Policies("Movies.Write");
        Description(b => b
            .Produces(204).ProducesProblem(404).ProducesProblem(412).ProducesProblem(428)
            .ClearDefaultProduces(200));
        Summary(s => s.Summary = "Delete movie");
    }

    public override async Task HandleAsync(DeleteMovieRequest req, CancellationToken ct)
    {
        var version = MovieException.RequireVersion(HttpContext.Request.Headers.IfMatch);
        await commands.DeleteAsync(req.MovieId, version, ct);
        await Send.NoContentAsync(ct);
    }
}