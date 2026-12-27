# Movies API | One movie, one version {#movies}

One .NET API owns the movie catalog. **A single SQL rowversion protects the entire edit**, including a change to just the order of the directors.

@meta locale=en

## Who can reach the catalog? {#hosting}

@architecture id=host-map title="Hosted request path"
| caller | API client | external |
| auth | Easy Auth | security |
| api | Movies API | backend |
| db | Azure SQL | database |
| monitor | Application Insights | cloud |
| caller > auth | HTTPS | emphasis |
| auth > api | Principal | security |
| api > db | Managed identity | emphasis |
| api > monitor | Production telemetry |

@steps id=access-path
| token | Authenticate | App Service validates the Entra token. An anonymous call stops with 401. | host-map | auth |
| role | Authorize | Movie reads accept either movie role. Writes require Movies.Write. A missing role returns 403. | host-map | api |
| store | Persist | The application uses its own identity, not the caller's. Schema changes use a different identity. | host-map | db |

## What does a client actually read? {#read}

| Request | Result | Consistency |
| --- | --- | --- |
| List | Summaries ordered by year and ID | Each page is independent |
| Details | Movie, genres, directors, credits and ETag | One snapshot across split queries |
| Directors or characters | One ordered collection | No movie ETag |

The same person can direct a movie and play a character. Use a request-local key to create that person once, then use the returned person ID on future edits. A credit ID identifies the performance, not the actor.

## Why can only one edit win? {#race}

@sequence id=edit-race title="Two valid requests, one successful replacement"
| actor alice | Editor A | external |
| actor api | Movies API | backend |
| actor sql | Azure SQL | database |
| actor bob | Editor B | external |
| alice | api | PUT with tag A |
| bob | api | PUT with tag A |
| api | sql | Both read version A |
| api | sql | Save first edit if A |
| sql | api | Committed as B | return |
| api | alice | 200 and tag B | return |
| api | sql | Save second edit if A |
| sql | api | No matching row | return |
| api | bob | 412: reload and merge | return |

The API checks the incoming version before editing. EF Core checks again when writing. Even a relationship-only replacement updates the movie row, so a second writer cannot silently overwrite the first.

## What reaches Azure? {#delivery}

@workflow id=promotion title="A release is selected, not rebuilt"
| build | Main build | backend |
| valid | Eligible artifact? | security |
| stop | Stop release | external |
| infra | Provision infrastructure | cloud |
| migrate | Apply reviewed SQL | database |
| web | Deploy matching ZIP | cloud |
| build > valid | Dispatch |
| valid > stop | No |
| valid > infra | Approved |
| infra > migrate | Release approval |
| migrate > web | Success |

Promote the same artifact ID across targets. SQL changes precede the application, so the previous binary must tolerate the new schema. A failed deployment does not reverse a migration.

## Which signal proves readiness? {#signals}

| Observation | What it proves | What it does not prove |
| --- | --- | --- |
| Anonymous live request returns 401 | The entrance rejects anonymous traffic | The API can query SQL |
| Authenticated live request returns 200 | The process answers | The schema is usable |
| Authenticated ready request returns 200 | The Movies query ran | Every write works |
| `movies.commits` increments | A save succeeded | The client received the response |

Paid targets alert on HTTP errors, response time, SQL CPU and failed ingress probes. A timeout can occur after a commit. Inspect persisted state before retrying a write, especially a non-idempotent POST.
