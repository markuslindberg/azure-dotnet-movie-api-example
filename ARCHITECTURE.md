# Movies API architecture

[Project](README.md) · [Interactive tour](docs/tour.html) · [Diagram gallery](docs/diagrams/README.md) · [Decisions](docs/decisions/README.md)

**One HTTP application, one relational database, one version per movie.**
Clients browse a catalog and edit movies with ordered credits. The API owns the
movie and its relationships. People and genres can outlive any one movie.
The most important boundary for a client is the distinction between a **list
summary** and an **editable movie**.

## Where does a request go?

[![An HTTPS client reaches Easy Auth on Windows App Service. The Movies API connects to Azure SQL and sends telemetry to workspace-based Application Insights.](docs/diagrams/azure-architecture.svg)](docs/diagrams/azure-architecture.svg)

*Hosted runtime, not the deployment pipeline.* App Service checks the Entra
token. The application checks roles. SQL sees the application's managed
identity, not the editor. [Bicep](infra/main.bicep) configures these resources;
the [deployment identities](docs/deployment.md) have separate responsibilities.

| Boundary | Local development | Azure |
| --- | --- | --- |
| Incoming request | Loopback, development writer | HTTPS, single-tenant Easy Auth, movie roles |
| Data | Docker volume, manually initialized | Azure SQL, reviewed migration before ZIP deployment |
| Diagnostics | Local Swagger and logs | Azure Monitor export in the Production runtime; alert rules on paid targets |

## How is the application organized?

[![FastEndpoints validates a request, then routes reads to MovieQueries or writes to MovieCommands. Both use the same scoped EF Core context type.](docs/diagrams/application.svg)](docs/diagrams/application.svg)

*These are calls inside one process.* Queries and commands share the same
database. There is no separate read store or synchronization worker.

| Responsibility | Where to change it |
| --- | --- |
| Startup, scoped services, middleware and exception mapping | [Program.cs](src/MoviesApi/Program.cs) |
| Routes, headers, responses and operation-specific validation | [Feature folders](src/MoviesApi/Features/Movies) |
| Reusable contracts, input rules and mapping | [Shared](src/MoviesApi/Features/Movies/Shared) |
| Read projections, cursor checks and snapshot reads | [MovieQueries](src/MoviesApi/Services/MovieQueries.cs) |
| Resolve references, edit relationships and save | [MovieCommands](src/MoviesApi/Services/MovieCommands.cs) |
| Entity state and database constraints | [Domain model](src/MoviesApi/Domain/Movie.cs) and [MoviesDbContext](src/MoviesApi/Database/MoviesDbContext.cs) |

The services use EF Core directly. A generic repository would conceal the
different projection, tracking and transaction choices without removing the SQL dependency.

## Follow one edit

1. **Find** a movie. `GET /movies` returns summaries ordered by year and ID.
   Each page is independent. A changed year can move a result across a cursor.
2. **Read** details. A snapshot holds the three collections and the movie
   version together. Keep the quoted `ETag` response header.
3. **Replace** the entire document with `If-Match`. The server checks the
   version both when loading the movie and when saving it. Even reordering
   credits updates the root row.
4. **Reconcile** after `412`. Fetch current details and merge the intended
   change. Replaying an old body with a new tag can erase another editor's work.

See the [worked HTTP exchange](docs/api-contracts.md#create-read-and-replace),
[two-editor race](docs/core-flows.md#two-editors-one-winner) and [physical ERD](docs/data-model.md).

## What must operators know?

The release pairs an application ZIP with reviewed SQL. **Schema first** means
the old binary may briefly run against the new schema. A ZIP rollback cannot undo DDL.
The demo database can pause when idle or exhaust its free allowance. A live
process does not imply a ready database.

| Task | Guide |
| --- | --- |
| Run the example or change configuration | [Development](docs/development.md) |
| Understand who can call what | [Identity and access](docs/security.md) |
| Verify changes and interpret performance results | [Testing](docs/testing.md) |
| Promote an artifact or investigate a failed release | [Deployment](docs/deployment.md) |
| Distinguish ingress, process and SQL failures | [Operations](docs/observability.md) |
| Understand why SQL replaced Table Storage | [Five decision records](docs/decisions/README.md) |

For a guided walkthrough, download [the standalone HTML tour](docs/tour.html) and open it locally. All essential material is also available in Markdown.
