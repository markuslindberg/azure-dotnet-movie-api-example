# From a build to a running API

[Architecture](../ARCHITECTURE.md) / [Operator runbook](../infra/README.md) / [Health checks](observability.md)

**A push builds a candidate. A separate dispatch releases it.** The deployment
unit is an application ZIP and its matching SQL script. Use the numeric release
artifact ID, not a workflow run ID or the SBOM artifact.

[![A successful main build can be selected for release. Ineligible artifacts stop before provisioning. Approved releases migrate before deploying and then check health.](diagrams/release.svg)](diagrams/release.svg)

*The green path assumes the target's GitHub environments have been protected
and reviewers approve both stages.* Environment configuration is an operator
prerequisite, not a property of the ZIP.

## What runs when?

| Trigger | Work | Result |
| --- | --- | --- |
| Pull request | Lint workflows, compile Bicep, locked restore, build, test, compare migrations, publish and generate SBOM | Review evidence, no Azure deployment |
| Push to `main` | Build and package; submit dependency inventory | Candidate identified by artifact ID and source SHA |
| Manual dispatch on `main` | Check candidate provenance and target billing, provision, release and verify | One target per dispatch; releases queue across targets |

The [workflow](../.github/workflows/pipeline.yml) uses infrastructure and
database scripts from the selected revision. Promote the **same ID** from
staging to production. Release and SBOM artifacts request 30 days' retention.

## Prepare the target

Use a dedicated resource group tagged for exactly one target. Configure
single-tenant Entra, protected environments, OIDC identities and SQL networking
using the [operator runbook](../infra/README.md#prepare-a-new-environment).
The [demo bootstrap](../infra/README.md#bootstrap-demo-from-macos-or-linux)
prepares identities and variables, not the application. Repeat it after first
provisioning and before approving the first release to assign resource scopes.

| Target | App Service and SQL | Release access |
| --- | --- | --- |
| [Demo](../infra/demo.bicepparam) | Windows F1, SQL free limit and idle pause; no paid alert rules | Hosted runner, temporary SQL firewall entry |
| [Staging](../infra/staging.bicepparam) and [production](../infra/production.bicepparam) | Windows B1, Always On, serverless SQL without idle pause, paid monitoring | Dedicated runners with static egress, operator-managed rules, explicit billing consent |

> [!WARNING]
> Demo can still incur charges. Free-limit exhaustion can pause SQL until the
> next month. Direct Bicep deployment does not enforce the workflow billing checkbox.

## Review the handoffs

1. **Infrastructure identity:** provision [App Service, SQL, managed identity and monitoring](../infra/main.bicep).
   Verify the target group, Easy Auth and permitted outbound IPs.
2. **SQL bootstrap identity:** create contained users and grant the migrator
   schema permissions. Azure resource access does not grant database access.
3. **Migrator:** apply the [reviewed idempotent script](../infra/migrations.sql).
   The bootstrap identity then grants runtime access to the migrated tables.
   See [database.ps1](../infra/database.ps1). The API never upgrades its own schema.
4. **Web identity:** on demo, remove and verify the temporary runner firewall
   rule before deploying the ZIP. Check anonymous `401` and authenticated `200`
   on both health routes. On paid targets, remove the runner rule manually.

## If a release stops

Inspect the failed stage, deployment logs and migration history before retrying.
After a cancelled demo job check for abandoned runner rules; they do not expire.
Use backward-compatible schema changes so old and new binaries can coexist
during rollout. Redeploy an older ZIP only if compatible with the actual
schema. Otherwise plan a reviewed forward fix. See the
[recovery and firewall instructions](../infra/README.md#review-and-release).
