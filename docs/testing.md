# Testing and quality

[Architecture](../ARCHITECTURE.md) / [Project](../README.md)

## Verify a change
Run `dotnet test` with Docker running. xUnit, WebApplicationFactory and
Testcontainers use a separate disposable Azure SQL database, not the Compose
volume. Tests exercise migrations, persisted results, relationship preservation,
rollback, concurrency and paging. `dotnet run -c Release --file infra/CheckMigrations.cs`
compares the deployment script with the compiled EF migrations offline.

CI uses `dotnet restore --locked-mode` and caches NuGet packages using the
committed lock files. After changing dependencies, run `dotnet restore --force-evaluate`
and commit the updated lock files. The Actions summary shows test counts and
line/branch coverage. TRX and Cobertura reports are retained for 14 days,
including on test failures.

| Change | Evidence to inspect |
| --- | --- |
| Input or response shape | [Contract tests](../tests/MoviesApi.Tests/MovieContractTests.cs) reject summaries as replacements and distinguish explicit clears from null collections. |
| Endpoint, relationship or query | [Endpoint tests](../tests/MoviesApi.Tests/Integration/EndpointsTest.cs) check stored state, ordering, cursor ties and rollback after a failed credit insert. |
| Concurrent edit | The race test requires one winner and rejects stale relationship writes. See the [sequence](core-flows.md#two-editors-one-winner). |
| Authentication | The [fixture](../tests/MoviesApi.Tests/Integration/ApiFixture.cs) exercises local and simulated hosted principals. Only deployed smoke checks exercise real Easy Auth. |

The fixture runs EF migrations twice. This is distinct from executing the
reviewed SQL file twice against a disposable database before release. See the
[release guide](deployment.md) and [CI definition](../.github/workflows/pipeline.yml).

## Local performance baseline

Run the [explicit workload](../tests/MoviesApi.Tests/Integration/MovieBaseline.cs)
separately with Docker running:

```sh
dotnet test -c Release --explicit only --filter-class MoviesApi.Tests.Integration.MovieBaseline --output Detailed --show-live-output on
```

Reference run: macOS arm64, SDK 10.0.403, Release, in-process HTTP and the
fixture's pinned Azure SQL container. The workload seeds 100 Drama movies,
warms up for 10 iterations, then takes 100 samples per row. Each iteration
retains one large movie. Callers rotate every five iterations under the
normal rate limits. Each race uses one ETag and requires one 200 and one 412.

| Operation | p50 / p95 / p99 (ms) | Ops/s | EF commands | SQL round trips |
|---|---:|---:|---:|---:|
| POST 3 credits | 6.46 / 13.41 / 36.13 | 126.7 | 3 | 5 |
| POST 50 credits | 15.07 / 22.09 / 44.35 | 64.0 | 5 | 7 |
| GET detail, 3 credits | 4.87 / 15.76 / 18.89 | 156.4 | 4 | 6 |
| GET characters | 1.86 / 7.75 / 8.12 | 365.5 | 1 | 1 |
| GET directors | 1.64 / 3.44 / 10.17 | 494.1 | 1 | 1 |
| GET Drama, 10 items | 1.95 / 3.38 / 4.15 | 457.6 | 1 | 1 |
| GET Drama, 100 items | 2.29 / 3.61 / 3.70 | 413.3 | 1 | 1 |
| PUT 3 to 50 credits | 18.92 / 32.71 / 59.43 | 47.5 | 9 | 11 |
| PUT race, pair of replacements | 18.63 / 50.70 / 69.38 | 45.6 | 15 | 19 |
| DELETE | 9.59 / 21.84 / 31.90 | 90.4 | 2 | 2 |

Latency includes response buffering. Ops/s is the reciprocal of mean duration
for one sequential caller (pairs/s for the race), not peak throughput.
EF counts command executions, including batches. SqlClient `ServerRoundtrips`
also includes transaction traffic after opening the connection. Counts were
constant in this run; race timing can change them. Compare repeated runs on
the same hardware. These figures exclude public networking, real token
validation, Azure throttling and cold starts; they are not production SLOs.

## Static Code Analyzers
In addition to .NET source code analysis, which is enabled by default, this project uses the following third-party analyzer:

* [SonarAnalyzer.CSharp](https://github.com/SonarSource/sonar-dotnet)

[CodeQL](../.github/workflows/codeql.yml) traces a Release build using the SDK
selected by [global.json](../global.json) and a locked solution restore. It also
builds the standalone migration checker because it is outside the solution.
After changing the build, check C# analysis quality in GitHub's CodeQL tool
status page even if the workflow passes.

## Software Bill Of Materials (SBOM)
GitHub Actions verifies a pinned [Microsoft SBOM Tool](https://github.com/microsoft/sbom-tool)
download and generates SPDX 2.2 from the published application. Match
`sbom-<commit SHA>` to `release-<commit SHA>`. Only pushes to main submit
the manifest to GitHub's dependency graph.

Keep GitHub's automatic NuGet dependency submission enabled alongside the
release SBOM. It reports project dependencies, including test packages that
are not shipped with the API. If the managed job warns about cache writes or
SDK package detection, check that the snapshot was created and that both
projects appear in the dependency graph.
