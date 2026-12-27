# Movies API

Movies API example using .NET 10, [FastEndpoints](https://fast-endpoints.com/), EF Core and Azure SQL Database.

[![Main Workflow](https://github.com/markuslindberg/azure-dotnet-movie-api-example/actions/workflows/pipeline.yml/badge.svg)](https://github.com/markuslindberg/azure-dotnet-movie-api-example/actions/workflows/pipeline.yml)
[![CodeQL](https://github.com/markuslindberg/azure-dotnet-movie-api-example/actions/workflows/codeql.yml/badge.svg)](https://github.com/markuslindberg/azure-dotnet-movie-api-example/actions/workflows/codeql.yml)
[![License](https://img.shields.io/github/license/markuslindberg/azure-dotnet-movie-api-example.svg)](LICENSE.md)

**[Architecture](ARCHITECTURE.md) · [Local setup](docs/development.md) · [HTTP reference](docs/api-contracts.md) · [Deploy to Azure](docs/deployment.md)**

What happens when two editors change the same movie? This example uses a
single SQL version to protect the title, genres, directors and credits together.
The first edit wins; the second client gets `412` and can reconcile its changes.

[![App Service authenticates callers, the API accesses Azure SQL using managed identity and exports Production telemetry to Application Insights.](docs/diagrams/azure-architecture.svg)](docs/diagrams/azure-architecture.svg)

*Hosted topology.* Locally the .NET process talks to a SQL container. You don't need an Azure subscription to try the API.

## Quick start

1. Install the .NET 10 SDK and Docker. Follow the [database setup](docs/development.md) to create `Movies`, apply the schema and set `ConnectionStrings__Movies`.
2. Run `dotnet run --project src/MoviesApi --launch-profile http` from the repository root.
3. Open [Swagger](http://localhost:5291/swagger) or try a request:

```sh
curl -i 'http://localhost:5291/movies?pageSize=5'
```

A fresh database returns an empty `items` array. [Create and edit your first movie](docs/api-contracts.md#create-read-and-replace) to see the ETag change.

> [!WARNING]
> Keep local Development on loopback. It grants write access without credentials.
> In Azure, keep Easy Auth on every ingress path. The application does not validate bearer tokens itself.

## Explore the example

| I want to... | Start here |
| --- | --- |
| See how the pieces fit | [Architecture overview](ARCHITECTURE.md) or [offline tour](docs/tour.html) (download and open locally) |
| List, create, read, replace or delete movies | [Endpoints, related collections and errors](docs/api-contracts.md) |
| Understand filtering and concurrent edits | [Request flows](docs/core-flows.md) and [database schema](docs/data-model.md) |
| Configure access or investigate a failure | [Identity and limits](docs/security.md) and [health checks](docs/observability.md) |
| Verify a change | [Testing, benchmarks and SBOM](docs/testing.md) |
| Release an artifact | [Delivery model](docs/deployment.md) and [operator instructions](infra/README.md) |
| Understand the trade-offs | [Architecture decisions](docs/decisions/README.md) |
