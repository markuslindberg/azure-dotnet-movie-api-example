# HTTP contracts

[Architecture](../ARCHITECTURE.md) / [Project](../README.md)

## Endpoints

Use JSON and a 26-character movie ULID in the path. Hosted GETs require
`Movies.Read` or `Movies.Write`; edits require `Movies.Write`. [Health routes](observability.md)
require authentication but no movie role. Swagger is [local only](development.md).

| Paths | Method | Description|
| :---  | :---   | :---       |
|`/movies`|GET|200: summary `items` and optional `nextCursor`|
|`/movies`|POST|201: details, `Location`, `ETag`|
|`/movies/{movieId}`|GET|200: details and `ETag`|
|`/movies/{movieId}`|PUT|200: replacement details and new `ETag`; requires `If-Match`|
|`/movies/{movieId}`|DELETE|204: no body; requires `If-Match`|
|`/movies/{movieId}/characters`|GET|200: ordered credits with nested actors|
|`/movies/{movieId}/directors`|GET|200: ordered people with ID and name|

`GET /movies?genre=Drama&yearMin=2000&yearMax=2025&pageSize=50` uses optional
inclusive filters, ordered by year then ULID. Pass `nextCursor` as `cursor`
with the same filters. Default page size is 50, maximum 100. Summaries omit
relationships. Retrieve details before editing; a summary is not a replacement.

Page size must be at least 1. The [list validator](../src/MoviesApi/Features/Movies/List/GetMoviesRequestValidator.cs)
limits genre to 80 characters and cursor to 1024. Treat the cursor as opaque.
On the final page the null cursor is omitted.

## Create, read and replace

These examples use illustrative server-generated values. Substitute the actual
IDs and quoted tags from your responses. Start with `POST /movies` and
`Content-Type: application/json`:

```json
{
  "title": "The Last Screening",
  "year": 2025,
  "runtime": 104,
  "rating": 8.2,
  "genres": [{"name": "Drama"}, {"name": "Mystery"}],
  "directors": [{"name": "Sam Lee", "key": "sam"}],
  "characters": [{"name": "Jo", "role": "Lead", "actor": {"ref": "sam"}}]
}
```

POST returns 201, a `Location`, a quoted `ETag` and details with server-assigned IDs.

```http
HTTP/1.1 201 Created
Location: /movies/01J00000000000000000000001
ETag: "AAAAAAAAAAE="
```

`GET /movies/01J00000000000000000000001` returns `200`, the current ETag
and details like these. Notice that Sam's ID appears twice:

```json
{
  "movieId": "01J00000000000000000000001",
  "title": "The Last Screening", "year": 2025, "runtime": 104, "rating": 8.2,
  "genres": [
    {"id":"01J00000000000000000000002","name":"Drama"},
    {"id":"01J00000000000000000000003","name":"Mystery"}
  ],
  "directors": [{"id":"01J00000000000000000000004","name":"Sam Lee"}],
  "characters": [{"id":"01J00000000000000000000005","name":"Jo","role":"Lead",
    "actor":{"id":"01J00000000000000000000004","name":"Sam Lee"}}]
}
```

To correct the runtime to 106 minutes, build a **new input** using the returned
IDs. Do not send the entire response back: named references take an ID or a
name, not both.

```http
PUT /movies/01J00000000000000000000001 HTTP/1.1
Host: localhost:5291
Content-Type: application/json
If-Match: "AAAAAAAAAAE="

{
  "title": "The Last Screening", "year": 2025, "runtime": 106, "rating": 8.2,
  "genres": [{"id":"01J00000000000000000000002"},{"id":"01J00000000000000000000003"}],
  "directors": [{"id":"01J00000000000000000000004"}],
  "characters": [{"id":"01J00000000000000000000005","name":"Jo","role":"Lead",
    "actor":{"id":"01J00000000000000000000004"}}]
}
```

Success returns `200` and updated details. Use the **new** ETag for the next
PUT or DELETE. Reusing the old one now returns `412`.

## Input rules

Use `{"id":"<existing ULID>"}` **instead of** a name to reuse a person or genre.
Names alone always create people; use returned IDs on later edits. Keys exist only
within one request. Genres match by trimmed uppercase name. Include a character's
credit ID to keep it, or omit the ID to create a new credit.

PUT requires all fields and all three arrays. `[]` explicitly clears links;
omitted or null lists are invalid. The route determines the movie ID.
Supply the current quoted `ETag` as `If-Match` for PUT and DELETE. A missing
precondition returns 428, a malformed one 400 and a stale one 412. Re-read and
reconcile before submitting again. A concurrent uniqueness conflict returns 409.
POST is not idempotent; do not blindly retry after an uncertain commit.

Limits: title 200 characters, year 1000-9999, runtime 1-1440 minutes, rating
0-10, 20 genres (80 characters each), 30 directors, 500 credits, 150 characters
per person or character name, 100 per role and 50 per local key.

See [transport contracts](../src/MoviesApi/Features/Movies/Shared/MovieContracts.cs),
[input validation](../src/MoviesApi/Features/Movies/Shared/MovieInputValidator.cs)
and [version parsing](../src/MoviesApi/Services/MovieException.cs).

## Handling failures

Application errors use Problem Details. For example, a stale edit returns
`412` with these fields (additional fields omitted):

```json
{"status":412,"title":"The movie has changed. Retrieve its current ETag."}
```

| Status | What to do |
| --- | --- |
| 400 | Correct invalid fields, duplicate links, unknown references, mismatched cursor filters or a malformed tag. |
| 401 / 403 | Check authentication, then role assignments. Platform errors may have a different body. |
| 404 | Verify the movie still exists. |
| 409 | Reload after a SQL uniqueness conflict. |
| 412 / 428 | Reconcile a stale edit or supply the missing `If-Match`. Wildcards, lists and weak tags are not accepted. |
| 413 / 429 | Reduce body size or wait for the next [quota window](security.md). |
| 500 / 503 / 504 | Investigate unexpected errors, SQL availability or the request deadline. Check write outcomes before retrying. |

Retain `traceId` when present for [diagnostics](observability.md). The
[exception handler](../src/MoviesApi/Program.cs) maps known application and SQL
errors; clients should branch on status, not exact prose.
