# Movies API deployment

[Architecture](../ARCHITECTURE.md) · [Release workflow and target comparison](../docs/deployment.md) · [Health checks](../docs/observability.md)

Commit the complete idempotent `infra/migrations.sql` with the API migrations
and matching model snapshot. No EF CLI installation, tool restore or
generation in CI. From the repository root, `dotnet run -c Release
--file infra/CheckMigrations.cs` compares the reviewed file with EF's in-memory
idempotent script and checks the snapshot. This does not execute the SQL:
test it twice on a disposable empty database before approval.

## Bootstrap demo from macOS or Linux

Use [bootstrap.sh](./bootstrap.sh) instead of manually creating the demo groups,
identities, OIDC trusts and GitHub variables below. It requires Bash 3.2+, `az`,
`gh`, `jq`, permission to create Entra apps and grant application roles, Azure
resource group creation, custom role definition and role assignment rights, and GitHub environment
administration. No client secrets or local PowerShell installation are needed.

1. In GitHub Settings > Environments, create `movies-infra` and `movies-release`.
   For each, add yourself as a required reviewer and leave **Prevent self-review**
   unchecked for solo deployments. Select **Selected branches and tags** with
   only a `main` branch rule.
2. From the intended repository root, run:

   ```sh
   az login
   az account set --subscription "<subscription-id>"
   gh auth login
   ./infra/bootstrap.sh demo
   ```

   Check the printed tenant, subscription and repository before confirming.
   `AZURE_LOCATION` defaults to `swedencentral`; use the same region on reruns.
   This creates `rg-movies-demo`, a separate `rg-movies-identities-demo` for
   four federated user-assigned managed identities, and a single-tenant
   `movies-api-demo` registration. It grants the web identity `Movies.Health`
   for authenticated smoke tests, not movie access. Assign movie roles to your
   own callers separately. The script sets or replaces the demo variables listed
   below. It does not provision the API. Demo needs no self-hosted runner.
3. Follow the release instructions below. **After provisioning but before
   approving the first release**, rerun the script to grant Website Contributor
   on the new site and the custom firewall role on the demo SQL server. Allow
   time for RBAC propagation. Repeat if you replace either resource.

The script retries missing Entra principals for up to 12 five-second waits
when assigning `Movies.Health`. If replication takes longer, rerun the same
command without deleting the identities. For other errors, resolve the cause before rerunning; completed
steps are not rolled back. Do not run concurrent bootstraps. Existing unrelated
groups and registrations are not migrated. Keep the identity group for the
lifetime of the deployment. The manual instructions also cover paid targets.

## Prepare a new environment

Use a dedicated, initially empty Azure public cloud resource group **per target**.
Set its `environment` tag to exactly `demo`, `staging` or `production` before
dispatch. Provisioning checks this tag and the subscription/group ID before
deployment. Never retag a group to switch targets. Its location sets the region;
names derive from its ID, with an additional prefix for paid targets. Do not
adopt legacy groups. There is no data copy, in-place promotion or state cleanup.

| Target / parameter file | GitHub environments (provision → release) | Runner label |
| --- | --- | --- |
| `demo` (default) / `demo.bicepparam` | `movies-infra` → `movies-release` | GitHub-hosted `ubuntu-latest` |
| `staging` / `staging.bicepparam` | `movies-staging-infra` → `movies-staging-release` | `movies-staging-deploy` |
| `production` / `production.bicepparam` | `movies-production-infra` → `movies-production-release` | `movies-production-deploy` |

Demo keeps Windows F1 and free-limit SQL, without alert resources. Paid targets
use Windows Basic B1 with Always On, General Purpose serverless SQL (0.5–2
vCores, no free limit or idle pause), Azure Monitor rules and a billable Standard
availability test. Budget for continuous charges even when idle. Choosing a paid
parameter file directly also incurs these charges on deployment; the dispatch
checkbox and group-tag guard apply only in GitHub Actions.

1. Confirm provider registrations, available database quota, serverless GP
   Gen5 2 vCores, Windows plan and .NET 10 support in the region. For demo,
   check Azure SQL [free tier eligibility](https://learn.microsoft.com/azure/azure-sql/database/free-tier).
   No paid fallback is selected. Validation cannot
   guarantee capacity. Inspect any partially provisioned resources on failure.
   The 60-minute idle pause resumes on demand; exhaustion with `AutoPause`
   can leave SQL unavailable until next month. Monitor remaining free vCore
   seconds (100,000/month), data and backup storage (32 GB each). Budget
   separately for Log Analytics, Application Insights, networking and runners.
2. Register a single-tenant Entra API with identifier `api://<API_CLIENT_ID>`
   and access token version 2. Authorize the web deployment principal for
   app-only smoke requests (application role and admin consent). Restrict
   enterprise app assignment to intended callers. Define Entra app roles
   `Movies.Read` (GET) and `Movies.Write` (GET, POST, PUT, DELETE) for the
   intended caller types. Assign them before rollout and obtain fresh tokens.
   Health-only smoke callers need neither movie role. Easy Auth checks tenant,
   issuer and audience; the API checks the roles in the App Service principal.
   Keep Easy Auth enabled on every ingress path. The API requires the platform's
   `WEBSITE_AUTH_ENABLED` signal, principal and Entra object ID. Never simulate
   these in a deployed environment. No interactive login or client secret is needed.
3. Pre-create and protect each pair of GitHub environments above with
   required reviewers and main-only rules. Prevent self-approval for staging
   and production; demo allows self-approval. Create separate OIDC
   federations with subject `repo:OWNER/REPO:environment:ENVIRONMENT`,
   audience `api://AzureADTokenExchange`. Never reuse identities or API
   registrations across targets. Set matching **environment variables** (not
   repository defaults) in both environments of each pair: `AZURE_TENANT_ID`,
   `AZURE_SUBSCRIPTION_ID`, `API_CLIENT_ID`, `MOVIES_RESOURCE_GROUP`.
   Set `ALERT_EMAIL` to a monitored team alias in each paid infra environment.
   The address is visible in Azure resource configuration and deployment history.
   Configure these additional non-secret identity IDs:
   - `INFRA_CLIENT_ID` (infra): deployment and resource management
     only in the new group (e.g. group Contributor, no role assignment).
   - `BOOTSTRAP_CLIENT_ID` (release): `movies-bootstrap` service
     principal, SQL Entra administrator. Supply its enterprise application
     **object ID** as `BOOTSTRAP_OBJECT_ID` in infra for Bicep.
   - `MIGRATION_CLIENT_ID` (release): distinct SQL migrator, no Azure
     resource permissions. Bootstrap uses **client IDs** for contained users;
     Azure RBAC alone does not grant SQL access. Review schema-level grants
     before changing migrations. Runtime gets table grants only, not DDL.
   - `WEB_CLIENT_ID` (release): Website Contributor scoped to the
     new app, assigned by an operator after provisioning, plus smoke access.
     For demo only, also assign a custom role with just
     `Microsoft.Sql/servers/firewallRules/{read,write,delete}` at the SQL server
     scope. This allows managing **all** rules on that server, not SQL data.
4. For staging and production use an ephemeral, trusted Linux x64 runner per target labelled as above with
   dedicated static outbound IPv4, Azure CLI, PowerShell 7, SqlServer module
   22+, curl and bash. Restrict its runner group to the protected workflow on
   main; never run PRs there. Use GitHub environment secrets or Key Vault for
   any additional sensitive inputs, never checked-in parameters or outputs.

## Review and release

From the repository root, export `API_CLIENT_ID` and `BOOTSTRAP_OBJECT_ID`
as above (also `ALERT_EMAIL` for paid profiles). Replace `demo` in the examples
only for an approved target. Run the last two commands only with separate Azure authorization
and the intended tenant, subscription and fresh group selected:

```sh
az bicep build --file infra/main.bicep --stdout
az bicep build-params --file infra/demo.bicepparam --stdout
actionlint
az deployment group validate -g "$MOVIES_RESOURCE_GROUP" -p infra/demo.bicepparam
az deployment group what-if -g "$MOVIES_RESOURCE_GROUP" -p infra/demo.bicepparam
```

PRs run credential-free CI with Docker/Testcontainers. New commits cancel
outdated builds on the same PR. Pushes to main also submit the SBOM.

1. Open a **successful push to main** in Actions. Copy the numeric **release
   artifact ID** from its summary (not the run ID). Release ZIP/SQL pairs and
   SBOMs are retained for 30 days, subject to repository limits.
2. Dispatch the pipeline on main with `artifact_id` and the target. Leave
   `accept_paid` off for demo. Staging and production each require a separate
   dispatch with `accept_paid` checked. Releases queue serially across targets.
3. Review the linked source commit, SQL and ZIP before approving infrastructure.
   Both Bicep and database scripts come from that commit, not the latest main.
   Test staging before approving production and reuse the **same artifact ID**
   to promote the exact binaries and SQL without rebuilding.

Verify billing settings and Easy Auth after provisioning. Never enable the
SQL "Allow Azure services" exception.

**Demo:** Provisioning synchronizes `movies-app-<IPv4-with-dashes>` rules with
App Service outbound IPv4 addresses, removing obsolete managed entries. The
hosted release job installs the SqlServer PowerShell module, discovers its
public IPv4 via `https://api.ipify.org` and opens only that address as
`movies-runner-<run-id>-<attempt>`. It retries the initial SQL read during
firewall propagation, not writes. After database operations it attempts removal
even on failure, and checks removal before deploying the ZIP. These rules have
no automatic expiry. On cancellation, runner loss or cleanup failure, inspect
SQL Server > Networking and remove the abandoned runner rule immediately.
The next serialized demo release also removes abandoned runner rules. Reserve
both naming patterns for this pipeline alone. If outbound IPs differ between
HTTPS and SQL, investigate networking rather than allowing a wider range.
Use a new main artifact containing [demo-firewall.sh](./demo-firewall.sh).

**Staging and production:** Before approving release, an authorized operator must
allow only the reported App Service outbound addresses and dedicated runner
IPv4 as individual SQL firewall rules.
Remove stale IPs on changes and the runner rule after release. F1 uses shared
egress; Entra-only SQL and verified TLS remain essential.

Release validates the downloaded pair, bootstraps users, runs SQL as the
migrator, grants runtime access, then deploys the ZIP. App Service supplies
`ConnectionStrings__Movies` with a user-assigned identity. Check both
`/health/live` and `/health/ready`: anonymous HTTPS must return 401 and an
authorized API bearer token must return 200. Do not poll readiness continuously.

Use backward-compatible expand/contract migrations. On failure stop, inspect
deployment logs and migration history before retrying; never blindly undo DDL.
Redeploy a retained known-good ZIP only if compatible with the current schema;
otherwise review a forward fix or separately authorize recovery to a new
database after checking restore support and costs. F1 has no staging slot.

## Paid target alerts

Use Azure Monitor → Action groups → `movies-<target>-on-call` → Test to
confirm delivery to the right team before release. Check fired and resolved
notifications, inspect the affected target and correlate with deployment times.
Account for [Azure Monitor pricing](https://azure.microsoft.com/pricing/details/monitor/).

Rules evaluate every minute over five minutes:

| Signal | Trigger | First response |
| --- | --- | --- |
| App Service `Http5xx` | ≥5 total | Inspect failed requests and recent releases in Application Insights. |
| App Service `HttpResponseTime` | ≥2 s average | Compare request and SQL dependency durations. |
| SQL database `cpu_percent` | ≥85% average | Inspect Query Store for expensive queries or plan regressions. |
| Standard availability test | ≥3 of 5 locations failing | Check DNS, TLS and Easy Auth, then repeat authenticated smoke checks. |

The [Standard test](https://learn.microsoft.com/azure/azure-monitor/app/availability)
requests `/health/live` anonymously every five minutes per location, expecting
**401**, without storing a token or bypassing authentication. It verifies ingress,
not application or SQL readiness. No traffic can mean no application metrics;
do not treat silent alerts as evidence that authenticated requests succeed.
