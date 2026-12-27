# ADR 5: Server IDs and conditional writes

[Decisions](README.md) / [Related guide](../api-contracts.md)

**Status:** Accepted

## Context

Two editors can independently replace the same complete movie document.

## Decision

Server-generated ULIDs give a stable tie-breaker for movies in the same year.
IDs identify records, not versions. After two writers read the same ETag,
only one replacement can commit: EF checks the root rowversion even when
only links change. The loser must fetch fresh details and reconcile, not
replay a stale full replacement.

## Consequences

Clients need to retain a quoted ETag and handle 412 by reconciling edits.
