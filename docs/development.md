# Run the API locally

[Architecture](../ARCHITECTURE.md) / [Project](../README.md)

## Start from a fresh checkout

Run the commands from the repository root. [Compose](../compose.yaml) starts
only SQL on `127.0.0.1:1433`; the API runs directly on your machine.

Install the .NET 10 SDK and Docker with Linux containers. The official
[Azure SQL Database container](https://learn.microsoft.com/azure/azure-sql/database/azure-sql-database-container-quickstart?view=azuresql)
is a development and CI preview with native Apple Silicon and x64 support.
Allow two CPU cores, 4 GB of memory and 10 GB of free disk space.

Set `MSSQL_SA_PASSWORD` to a strong local-only password in the shell or an
untracked `.env`. Start the database and create `Movies` once:

```sh
docker compose up -d --wait
docker compose exec -T sql sh -c 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d master -Q "CREATE DATABASE Movies"'
```

After the database is online, apply the reviewed, idempotent schema. Repeat this
step when migrations change. The API never migrates or seeds data on startup.

```sh
docker compose exec -T sql sh -c 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d Movies' < infra/migrations.sql
```

Configure `ConnectionStrings__Movies` in the **API process** using a private
environment or local secrets manager. Example format for the disposable local
database only: `Server=127.0.0.1,1433;Database=Movies;User ID=sa;Password=<local password>;Encrypt=True;TrustServerCertificate=True`.
Compose does not export `.env` to the API process.

```sh
dotnet run --project src/MoviesApi --launch-profile http
```

Open [Swagger](http://localhost:5291/swagger). Keep the local API on loopback:
local Development grants write access without credentials and is the only
environment that serves Swagger. `docker compose down` preserves data.

## Confirm the result

```sh
curl -i http://localhost:5291/health/live
curl -i http://localhost:5291/health/ready
curl -i http://localhost:5291/movies
```

Expect `200` for all three. Readiness runs a query even on an empty database.
Then try the [create and update example](api-contracts.md#create-read-and-replace).

## Configuration reference

| Setting | Required where | Purpose or example |
| --- | --- | --- |
| `MSSQL_SA_PASSWORD` | Local Compose | Private local SQL password; never commit it. |
| `ConnectionStrings__Movies` | API, all environments | Overrides `ConnectionStrings:Movies` in JSON. Use the local format above or the Bicep-managed string on Azure. |
| `ASPNETCORE_ENVIRONMENT` | Local profile | `Development` in [launch settings](../src/MoviesApi/Properties/launchSettings.json). Production enables telemetry export. |
| `WEBSITE_SITE_NAME`, `WEBSITE_AUTH_ENABLED` | Hosted platform | App Service signals. Do not set them to simulate a hosted identity. |
| `WEBSITE_AUTH_AAD_ALLOWED_TENANTS` | App Service | Tenant restriction supplied by Bicep. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | Hosted telemetry | Supplied from Application Insights by [Bicep](../infra/main.bicep). |

The API uses the ASP.NET Core default builder. Environment variables override
JSON settings; command-line configuration has higher priority. Keep secrets out
of command history. [Deployment variables](../infra/README.md#prepare-a-new-environment)
belong to GitHub environments, not local application settings.

## Troubleshooting

| Symptom | First check |
| --- | --- |
| Compose is unhealthy | Check `docker compose ps`, Docker resources and the password used when the volume was first initialized. |
| Startup rejects the connection string | Check the API process, not just Compose. Both server and database must be named. |
| Live works but ready fails | Confirm `Movies` exists, the reviewed SQL was applied there and the caller can read the table. |
| Swagger missing locally | Confirm the `http` launch profile and local Development conditions. |

The [integration suite](testing.md) uses a different database. Passing it does
not initialize the Compose volume.
