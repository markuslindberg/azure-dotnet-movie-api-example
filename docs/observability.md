# Operations and telemetry

[Architecture](../ARCHITECTURE.md) / [Project](../README.md)

## Follow the signals

[![Successful writes produce OpenTelemetry metrics; separate platform metrics and anonymous probes feed paid Azure Monitor alerts.](diagrams/observability.svg)](diagrams/observability.svg)

*Application telemetry and infrastructure alerts have different switches.*
[Program.cs](../src/MoviesApi/Program.cs) checks the ASP.NET Core Production
environment. [Bicep](../infra/main.bicep) selects alert resources by deployment
target. A target named staging does not by itself select the ASP.NET environment.

Production exports OpenTelemetry to Azure Monitor. The `movies.commits`
counter records successful writes by `operation` (create, replace, delete).
Structured logs include the movie ID and operation, not request bodies.

[MovieCommands](../src/MoviesApi/Services/MovieCommands.cs) records the event
after saving, before sending the response. A commit is not proof of delivery.
Use Application Insights request and dependency durations to distinguish time
spent in the API from time waiting on SQL. Correlate with the operation,
movie ID, timestamp and available trace information.

## Diagnose an outage

| Check | Expected result | Interpretation |
| --- | --- | --- |
| Hosted anonymous GET to either health route | `401` | The authentication boundary rejects the request. No SQL test occurred. |
| Authenticated `GET /health/live` | `200` | The API can answer. No database dependency. |
| Authenticated `GET /health/ready` | `200` | A query against `Movies` succeeded, even if the table is empty. |
| Ready returns `503` | Investigate SQL | SQL error or the readiness query's five-second cancellation budget expired. |

When live succeeds but ready fails, check database pause state, firewall rules,
the runtime user's table grants and the migration history. Avoid continuous
readiness polling on demo. If a write timed out, inspect persisted state
before retrying; a second POST can create a second movie.

On paid targets [monitoring rules](../infra/monitoring.bicep) cover HTTP 5xx,
response time, SQL CPU and a five-location anonymous liveness test. Its
expected result is **401**, not 200. See [thresholds and first responses](../infra/README.md#paid-target-alerts).
Silent alerts do not prove authenticated traffic is healthy.
