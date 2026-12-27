# Storage and relationships

[Architecture](../ARCHITECTURE.md) / [Request flows](core-flows.md) / [Why SQL](decisions/0001-azure-sql.md)

## Which rows belong to a movie?

[![Movies has three child tables: MovieGenres links to Genres, MovieDirectors links to People and CharacterCredits references People through ActorId.](diagrams/data-model.svg)](diagrams/data-model.svg)

*Six application tables.* The many side allows zero rows. The EF bookkeeping
table `__EFMigrationsHistory` is separate. Compare the
[mapping](../src/MoviesApi/Database/MoviesDbContext.cs) with the [physical DDL](../infra/migrations.sql).

| Row | Identity and lifetime |
| --- | --- |
| `Movies` | Server ULID identifies the record. SQL `rowversion` changes on update. |
| `MovieGenres`, `MovieDirectors` | Composite primary keys disallow the same genre or director twice per movie. Removing a link does not remove the target. |
| `CharacterCredits` | A credit has its own ID. One actor can have multiple credits. Keeping the credit ID edits that performance in place. |
| `People` | Shared by directors and actors. Equal names do not imply equal identities. |
| `Genres` | Trimmed, invariant uppercase `NormalizedName` is unique. Display spelling is separate. |

All three child tables store `Position`. The API assigns it from input order
and sorts on it when reading. Movie deletion cascades to these children.
The foreign keys to people and genres use `NO ACTION`: a referenced record
cannot be deleted out from under a movie.

## How SQL supports the API

- **Paging:** `Movies(Year, Id)` matches the ordering. Primary and foreign
  IDs are canonical `varchar(26)` ULID text with `Latin1_General_100_BIN2`
  collation so comparisons use the same ordering as the cursor.
- **Genre lookup:** a unique normalized-name index finds the genre. The
  reverse `(GenreId, MovieId)` index complements the movie-first primary key.
- **Credits:** indexes on `ActorId` and `MovieId` support lookups in either
  direction. Directors have a separate `PersonId` index.
- **Constraints:** SQL checks year 1000–9999, runtime 1–1440 and rating 0–10.
  Collection sizes and local keys are [API rules](api-contracts.md), not SQL checks.

## Consistency boundaries

Reference lookups precede the save. One EF save transaction applies the movie,
links, new reference rows and credit changes together. A concurrent genre insert
can still conflict with the unique index. A detail read uses explicit `SNAPSHOT`
isolation; independently requested pages need not see the same catalog.

The [database release script](../infra/database.ps1) checks read-committed
snapshot mode. That is distinct from allowing explicit snapshot transactions.
If moving to a different SQL installation, verify both and exercise a detail
read: the readiness query alone does not test snapshot isolation.

Schema changes are [released separately from startup](deployment.md). There is
no automatic import from the previous Table Storage implementation.
