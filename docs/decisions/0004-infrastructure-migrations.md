# ADR 4: Bicep and reviewed migrations

[Decisions](README.md) / [Related guide](../deployment.md)

**Status:** Accepted

## Context

A release must pair a specific binary with the schema it expects.

## Decision

Use one Azure-native template rather than maintaining a second Pulumi stack.
The release packages the migration SQL with the matching application binary.
The migration identity applies schema changes before deployment; the runtime
identity needs data access, not permission to change the schema.

See the [Bicep deployment guide](../../infra/README.md) for a fresh environment,
App Service Easy Auth, managed identity and SQL permissions. At the free SQL
limit the demo database pauses until next month; other services can incur charges.

## Consequences

Schema changes must remain compatible with the running binary during deployment.
