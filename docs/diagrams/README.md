# Architecture diagrams

[Architecture](../../ARCHITECTURE.md) / [Offline walkthrough](../tour.html)

Select an image to open the full SVG. The HTML walkthrough is a separate,
self-contained download; open it in a browser rather than GitHub's source view.

| Question | Full-size diagram | Evidence |
| --- | --- | --- |
| Where does the API run? | [Azure topology](azure-architecture.svg) | [Hosting template](../../infra/main.bicep) |
| What runs in-process? | [Application](application.svg) | [Composition root](../../src/MoviesApi/Program.cs) |
| Why was a request rejected? | [Hosted access](access.svg) | [Handler](../../src/MoviesApi/EasyAuthHandler.cs) and [policies](../../src/MoviesApi/Program.cs) |
| When do references become rows? | [Creation](create.svg) | [Command service](../../src/MoviesApi/Services/MovieCommands.cs) |
| Which editor wins? | [Conditional write](conditional-write.svg) | [Commands](../../src/MoviesApi/Services/MovieCommands.cs) and [race test](../../tests/MoviesApi.Tests/Integration/EndpointsTest.cs) |
| When is there another page? | [Pagination](pagination.svg) | [Query service](../../src/MoviesApi/Services/MovieQueries.cs) |
| Which keys tie the catalog together? | [Physical ERD](data-model.svg) | [Migration SQL](../../infra/migrations.sql) |
| What gates a deployment? | [Release](release.svg) | [Pipeline](../../.github/workflows/pipeline.yml) |
| What triggers an alert? | [Telemetry](observability.svg) | [Instrumentation](../../src/MoviesApi/Program.cs) and [rules](../../infra/monitoring.bicep) |

## Update a diagram

Edit the matching [native JSON](sources) alongside the relevant change.
These portable inputs describe the working tree, not a pinned Git revision.
Check the evidence above before regenerating. With Node, Archify and Chrome
or Chromium available, run from the repository root with `ARCHIFY` set to the
absolute path of the skill directory:

```sh
(
  set -eu
  name=azure-architecture
  docs="$PWD/docs"
  spec="$docs/diagrams/sources/$name.json"
  type=$(node -p 'require(process.argv[1]).diagram_type' "$spec")
  cd "$(mktemp -d)"
  node "$ARCHIFY/bin/archify.mjs" finalize "$type" "$spec" "$name.html" --quality showcase --json
  node "$ARCHIFY/bin/export-svg.mjs" "$name.html" "$name.svg" auto
  cp "$name.svg" "$docs/diagrams/$name.svg"
)
```

For the [tour source](sources/tour.archify.md), use the Explainer renderer:

```sh
(
  set -eu
  docs="$PWD/docs"
  cd "$(mktemp -d)"
  node "$ARCHIFY/bin/archify.mjs" finalize explainer "$docs/diagrams/sources/tour.archify.md" tour.html --json
  cp tour.html "$docs/tour.html"
)
```

Review the exported result at normal Markdown width in light and dark themes.
Trace each branch to its outcome and check the caption still agrees. Keep
generation receipts and intermediate viewers outside the repository.
