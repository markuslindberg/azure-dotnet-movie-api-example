# ADR 1: Azure SQL instead of Table Storage

[Decisions](README.md) / [Related guide](../data-model.md)

**Status:** Accepted

## Context

A movie can have multiple genres, directors and credits. Clients need to filter without maintaining a separate search store.

## Decision

The original single-table NoSQL example supported inexpensive Azure hosting and
local development. Its movie partition and category index required independent
writes. New access patterns would require more projections and recovery logic.
SQL now maintains indexes and foreign keys over one movie row, shared people
and genres, ordered links and movie-owned credits. This is a breaking contract
change and a fresh database, not an import from Table Storage.

## Consequences

Existing Table Storage data is not migrated. Local integration now requires a SQL engine.
