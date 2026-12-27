# Identity and access

[Architecture](../ARCHITECTURE.md) / [Project](../README.md)

## Hosted requests

[![A protected detail request can stop at Easy Auth with 401, role checks with 403 or the limiter with 429 before reaching SQL.](diagrams/access.svg)](diagrams/access.svg)

*Read each rejection as an early exit.* The successful path shows a detail
request for an existing movie. Responses are logical returns to the caller
through the same App Service ingress.

Hosted requests require App Service Easy Auth with single-tenant Entra ID.
Assign `Movies.Read` for GET or `Movies.Write` for GET, POST, PUT and DELETE.
Health checks require authentication but no movie role. Missing identity
returns 401; an authenticated caller without the required role gets 403.
The API does not validate bearer tokens itself. Do not expose it directly
or manually set App Service authentication headers or platform flags.

[Bicep](../infra/main.bicep) configures HTTPS, the issuer, allowed audiences
and anonymous rejection. [EasyAuthHandler](../src/MoviesApi/EasyAuthHandler.cs)
requires enabled platform authentication, an Entra object ID and an `aad`
principal. It maps only the two movie roles. [Authorization policies](../src/MoviesApi/Program.cs)
apply before the rate limiter. A smoke-test identity can check health without
accessing catalog data.

> [!CAUTION]
> Development without `WEBSITE_SITE_NAME` grants a writer identity and enables
> Swagger. Do not use this configuration on a public host. A different hosting
> platform must provide a verified authentication mechanism before exposure.

## Request budgets

Each instance allows 120 reads and 30 writes per fixed minute per Entra
object ID (client IP locally). Excess requests return 429. Bodies are limited
to 2 MiB (413); the 30-second request timeout signals cancellation (504).
After a timeout check persisted state before retrying a write.

GET and HEAD share the read bucket, including health checks. The budgets are
per instance, not a shared capacity guarantee. The SQL command timeout is
separately set to 30 seconds.

## Database identity

The user-assigned runtime identity connects over encrypted SQL with certificate
validation. [Table grants](../infra/database.ps1) allow select and insert on
people and genres, plus update and delete on movies, credits and both link
tables. The migrator, not the API, receives schema permissions. A firewall
allowance is not a database grant.

See [release identities](../infra/README.md#prepare-a-new-environment) for setup
and [SECURITY.md](../SECURITY.md) for the reporting policy.
