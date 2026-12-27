# ADR 3: App Service authenticates, the API authorizes

[Decisions](README.md) / [Related guide](../security.md)

**Status:** Accepted

## Context

Hosted endpoints need a verified caller and different permissions for readers and editors.

## Decision

This example targets App Service. Easy Auth validates the tenant and audience
before [EasyAuthHandler](../../src/MoviesApi/EasyAuthHandler.cs) maps the platform
principal to the roles above. This avoids a second token validator, but requires
the platform to be the only ingress. For another host, replace the handler
with bearer validation before exposing the API. Never trust forwarded identity
headers from ordinary clients.

## Consequences

The host is part of the trust boundary. A reverse proxy alone is not a replacement for Easy Auth.
