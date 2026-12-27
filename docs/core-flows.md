# Request flows

[Architecture](../ARCHITECTURE.md) / [HTTP reference](api-contracts.md) / [Schema](data-model.md)

## Before an endpoint runs

[Program.cs](../src/MoviesApi/Program.cs) wraps the pipeline in exception handling
and status code pages. After routing, the request timeout starts, authentication
and authorization run, then rate limiting and the content-length guard. The web
server also limits body size. FastEndpoints binds and validates the request.
See the [hosted request sequence](security.md) for the early exits.

## Create a movie

[![POST rejects invalid input or unresolved references before saving. A successful save returns 201 with Location and ETag.](diagrams/create.svg)](diagrams/create.svg)

*The 400 responses are alternative exits, not steps in a successful request.*
The [endpoint](../src/MoviesApi/Features/Movies/Create/CreateMovieEndpoint.cs)
delegates to [MovieCommands](../src/MoviesApi/Services/MovieCommands.cs).
Adding an entity to the context does not write it to SQL.

1. Track a new movie and normalize genre names. Reuse matches or add new genres.
2. Resolve people by ID or create them by name. Bind request-local keys before
   resolving references so one person can direct and act.
3. Set link and credit positions from array order. Reject unknown references,
   duplicate links and repeated credit IDs.
4. Save all changes together. Only after success does the service count the
   commit and map the saved graph to details. A uniqueness race can return `409`.

## Browse without an offset

[![A mismatched cursor returns 400. A valid query reads one extra row to decide whether to issue a continuation.](diagrams/pagination.svg)](diagrams/pagination.svg)

*The cursor describes the last returned row, not the extra row.*
[MovieQueries](../src/MoviesApi/Services/MovieQueries.cs) applies genre and inclusive year
filters, then seeks to a later year or a larger ID in the same year. If the page
ends with `(2025, B)`, `(2025, C)` precedes `(2026, A)` on the next page
(letters stand for ordered ULIDs).

The cursor carries normalized genre and year bounds. Keep those filters fixed;
page size can change. There is no snapshot across pages. For a stable edit, use
the ID to read details rather than relying on the list.

## Read details or one collection

Detail GET uses a no-tracking split query inside a snapshot transaction.
One root and three ordered collections avoid multiplying rows: two genres,
three directors and ten characters would otherwise produce 60 combinations.
The returned ETag belongs to that snapshot.

The directors and characters routes project only the requested collection.
An existing movie with no entries gives `200` and `[]`; a missing movie gives
`404`. Neither collection response supplies a replacement document.

## Two editors, one winner

[![Two requests load version A. The first commits B; the second conditional save fails and returns 412.](diagrams/conditional-write.svg)](diagrams/conditional-write.svg)

*Tags A and B stand for opaque, quoted ETags.* Both requests can pass the
initial comparison. [Replace](../src/MoviesApi/Features/Movies/Replace/UpdateMovieEndpoint.cs)
loads the existing links and credits. The command marks the root title modified
even when unchanged, forcing a version-checked update for a relationship-only edit.
EF reports a lost race as a concurrency exception; the HTTP handler maps it to `412`.

[Delete](../src/MoviesApi/Features/Movies/Delete/DeleteMovieEndpoint.cs) uses the
same precondition and removes the root. SQL cascades the owned rows, leaving
shared reference records intact. Success is `204`. If the movie is already
absent at lookup the result is `404`, not a successful deletion.
