# ADR 2: Transactional relationships, not a category projection

[Decisions](README.md) / [Related guide](../core-flows.md)

**Status:** Accepted

## Context

Readers need a consistent detail view while writers reorder or remove relationships.

## Decision

Genre filters use indexed links rather than a separately maintained copy.
Each write commits the movie, inline records, links and credits in one EF
transaction. SQL rowversion protects even relationship-only replacements.
Deleting a movie cascades to credits and links, not shared people or genres.
Detail reads use a snapshot transaction so four queries see one version
without multiplying rows across collections. List pages are independent reads:
changing a sort key during traversal can move a movie across the cursor.

## Consequences

A detail read takes several SQL commands. Pagination does not freeze the catalog between requests.
