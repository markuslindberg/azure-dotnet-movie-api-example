#!/usr/bin/env bash
set -euo pipefail

fail() { echo "Error: $*" >&2; exit 1; }
[[ $# == 1 && $1 == demo ]] || fail "Usage: ./infra/bootstrap.sh demo"
for tool in az gh jq; do
  command -v "$tool" >/dev/null || fail "Install $tool first"
done

repo=$(gh repo view --json nameWithOwner --jq .nameWithOwner)
account=$(az account show -o json)
[[ $(jq -r .environmentName <<<"$account") == AzureCloud ]] || fail "Select Azure public cloud"
subscription=$(jq -er .id <<<"$account")
tenant=$(jq -er .tenantId <<<"$account")
location=${AZURE_LOCATION:-swedencentral}
group=rg-movies-demo
identities=rg-movies-identities-demo
api=movies-api-demo
graph=https://graph.microsoft.com/v1.0
marker="movies-bootstrap:$repo:$subscription:demo"
issuer=https://token.actions.githubusercontent.com
audience=api://AzureADTokenExchange

prefix=$(gh api "repos/$repo/actions/oidc/customization/sub" --jq 'select(.use_default) | .sub_claim_prefix')
[[ $prefix == "repo:$repo" || $prefix == repo:*@*/*@* ]] || fail "Unsupported GitHub OIDC subject prefix"
for env in movies-infra movies-release; do
  path="repos/$repo/environments/$env"
  settings=$(gh api "$path") || fail "Create and protect $env first (see infra/README.md)"
  jq -e '.deployment_branch_policy.custom_branch_policies and
    any(.protection_rules[]; .type == "required_reviewers" and (.reviewers | length > 0))' \
    <<<"$settings" >/dev/null || fail "$env needs a required reviewer (yourself is fine) and selected branches"
  policies=$(gh api "$path/deployment-branch-policies")
  jq -e '.total_count == 1 and .branch_policies[0].name == "main" and .branch_policies[0].type == "branch"' \
    <<<"$policies" >/dev/null || fail "Allow only the main branch in $env"
done

apps=$(az ad app list --display-name "$api" --all -o json |
  jq --arg name "$api" '[.[] | select(.displayName == $name)]')
jq -e --arg marker "$marker" 'length == 0 or (length == 1 and .[0].notes == $marker)' \
  <<<"$apps" >/dev/null || fail "Ambiguous or unrelated $api registration; inspect it manually"

for rg in "$group" "$identities"; do
  exists=$(az group exists -n "$rg" -o tsv)
  if [[ $exists == true ]]; then
    info=$(az group show -n "$rg" -o json)
    jq -e --arg repo "$repo" --arg loc "$location" \
      '.tags.moviesBootstrap == $repo and .tags.environment == "demo" and .location == $loc' \
      <<<"$info" >/dev/null || fail "Refusing to adopt or retag $rg"
  elif [[ $exists != false ]]; then
    fail "Could not verify $rg"
  fi
done

echo "Tenant: $tenant | Subscription: $subscription | GitHub: $repo"
echo "Configure $api, $group and $identities in $location, demo SQL firewall permissions and both demo environments."
read -r -p "Type demo to apply: " confirmation
[[ $confirmation == demo ]] || fail "Cancelled"

for rg in "$group" "$identities"; do
  exists=$(az group exists -n "$rg" -o tsv)
  if [[ $exists == false ]]; then
    az group create -n "$rg" -l "$location" --tags environment=demo moviesBootstrap="$repo" -o none
  fi
done

roles='[
  {"id":"70cfd7b8-1414-4cc0-b109-25cbd5c451fb","value":"Movies.Read","displayName":"Read movies","description":"Read movies","allowedMemberTypes":["User","Application"],"isEnabled":true},
  {"id":"17529cc4-ee32-41c9-864c-cec45acdd086","value":"Movies.Write","displayName":"Write movies","description":"Read and write movies","allowedMemberTypes":["User","Application"],"isEnabled":true},
  {"id":"5d723a58-bf91-4e1a-89eb-24bcb00b035e","value":"Movies.Health","displayName":"Health checks","description":"Check API health","allowedMemberTypes":["Application"],"isEnabled":true}
]'
if [[ $(jq length <<<"$apps") == 0 ]]; then
  body=$(jq -n --arg name "$api" --arg notes "$marker" --argjson roles "$roles" \
    '{displayName:$name, notes:$notes, signInAudience:"AzureADMyOrg", appRoles:$roles, api:{requestedAccessTokenVersion:2}}')
  app=$(az rest --method POST --uri "$graph/applications" --body "$body" -o json)
else
  app=$(jq '.[0]' <<<"$apps")
fi
api_id=$(jq -er .appId <<<"$app")
object_id=$(jq -er .id <<<"$app")
jq -e --argjson roles "$roles" '.signInAudience == "AzureADMyOrg" and .api.requestedAccessTokenVersion == 2 and
  (.appRoles | contains($roles)) and (.appRoles | length == 3)' <<<"$app" >/dev/null ||
  fail "Unexpected API roles or token settings"
if [[ $(jq '.identifierUris | length' <<<"$app") == 0 ]]; then
  az ad app update --id "$object_id" --identifier-uris "api://$api_id" -o none
else
  jq -e --arg uri "api://$api_id" '.identifierUris == [$uri]' <<<"$app" >/dev/null || fail "Unexpected API URI"
fi

sp=$(az ad sp list --filter "appId eq '$api_id'" --query '[0]' -o json)
if [[ -z $sp || $sp == null ]]; then
  sp=$(az rest --method POST --uri "$graph/servicePrincipals" \
    --body "{\"appId\":\"$api_id\",\"appRoleAssignmentRequired\":true}" -o json)
fi
api_sp=$(jq -er 'select(.appRoleAssignmentRequired) | .id' <<<"$sp") || fail "Require assignment on the API enterprise application"

identity() {
  local name=$1 subject="$prefix:environment:$2" item credentials
  item=$(az identity list -g "$identities" --query "[?name=='$name'] | [0]" -o json)
  if [[ -z $item || $item == null ]]; then
    item=$(az identity create -g "$identities" -n "$name" -l "$location" --tags moviesBootstrap="$repo" -o json)
  fi
  jq -e --arg repo "$repo" '.tags.moviesBootstrap == $repo and .principalId and .clientId' \
    <<<"$item" >/dev/null || fail "Unexpected identity $name"
  credentials=$(az identity federated-credential list -g "$identities" --identity-name "$name" -o json)
  if [[ $(jq length <<<"$credentials") == 0 ]]; then
    az identity federated-credential create -g "$identities" --identity-name "$name" -n github \
      --issuer "$issuer" --subject "$subject" --audiences "$audience" -o none
  else
    jq -e --arg sub "$subject" --arg iss "$issuer" --arg aud "$audience" \
      'length == 1 and .[0].subject == $sub and .[0].issuer == $iss and .[0].audiences == [$aud]' \
      <<<"$credentials" >/dev/null || fail "Unexpected federation on $name"
  fi
  printf '%s\n' "$item"
}

infra=$(identity id-movies-infra-demo movies-infra)
bootstrap=$(identity movies-bootstrap movies-release)
migration=$(identity id-movies-migration-demo movies-release)
web=$(identity id-movies-web-demo movies-release)
web_sp=$(jq -r .principalId <<<"$web")
health=$(jq -r '.[] | select(.value == "Movies.Health") | .id' <<<"$roles")
assignments="$graph/servicePrincipals/$web_sp/appRoleAssignments"

# Azure can return a managed identity before Graph can resolve its principal.
for ((attempt=1; ; attempt++)); do
  if grants=$(az rest --uri "$assignments" --only-show-errors -o json 2>&1); then
    jq -e '.value | type == "array"' <<<"$grants" >/dev/null || fail "Invalid Graph role assignment response"
    if jq -e --arg api "$api_sp" --arg role "$health" \
      'any(.value[]; .resourceId == $api and .appRoleId == $role)' <<<"$grants" >/dev/null; then
      break
    fi
    if error=$(az rest --method POST --uri "$assignments" --only-show-errors \
      --body "{\"resourceId\":\"$api_sp\",\"principalId\":\"$web_sp\",\"appRoleId\":\"$health\"}" -o none 2>&1); then
      break
    fi
  else
    error=$grants
  fi
  [[ $error == *Request_ResourceNotFound* && ( $error == *"$web_sp"* || $error == *"$api_sp"* ) ]] ||
    fail "$error"
  (( attempt < 13 )) || fail "Graph still cannot resolve the demo principals after 12 retries. Rerun bootstrap. $error"
  echo "Waiting for Entra to replicate the demo principals (retry $attempt/12)..." >&2
  sleep 5
done

grant() {
  local principal=$1 role=$2 scope=$3 count
  count=$(az role assignment list --scope "$scope" --role "$role" \
    --query "[?principalId=='$principal'] | length(@)" -o tsv)
  if [[ $count == 0 ]]; then
    az role assignment create --assignee-object-id "$principal" --assignee-principal-type ServicePrincipal \
      --role "$role" --scope "$scope" -o none
  fi
}
group_id="/subscriptions/$subscription/resourceGroups/$group"
grant "$(jq -r .principalId <<<"$infra")" Contributor "$group_id"
sites=$(az webapp list -g "$group" --query "[?tags.workload=='movies-api' && tags.environment=='demo'].id" -o json)
servers=$(az sql server list -g "$group" --query "[?tags.workload=='movies-api' && tags.environment=='demo'].id" -o json)
case "$(jq length <<<"$sites"):$(jq length <<<"$servers")" in
  0:0) echo "After provisioning, rerun before release approval to grant site and SQL firewall access." ;;
  1:1)
    server_id=$(jq -er '.[0]' <<<"$servers")
    role="Movies demo SQL firewall $subscription"
    actions='["Microsoft.Sql/servers/firewallRules/read","Microsoft.Sql/servers/firewallRules/write","Microsoft.Sql/servers/firewallRules/delete"]'
    definitions=$(az role definition list --scope "$group_id" --name "$role" -o json)
    if [[ $(jq length <<<"$definitions") == 0 ]]; then
      definition=$(jq -n --arg name "$role" --arg scope "$group_id" --argjson actions "$actions" \
        '{Name:$name, IsCustom:true, Description:"Manage demo SQL firewall rules during Movies releases",
          Actions:$actions, AssignableScopes:[$scope]}')
      role_id=$(az role definition create --role-definition "$definition" --query name -o tsv)
    else
      role_id=$(jq -er --arg scope "$group_id" --argjson actions "$actions" '
        select(length == 1) | .[0] |
        select(.roleType == "CustomRole" and .assignableScopes == [$scope] and
          (.permissions | length == 1) and (.permissions[0] |
            (.actions | sort) == ($actions | sort) and (.dataActions | length == 0) and
            (.notActions | length == 0) and (.notDataActions | length == 0))) | .name' \
        <<<"$definitions") || fail "Unexpected permissions on $role; inspect before granting access"
    fi
    [[ -n $role_id ]] || fail "Missing SQL firewall role ID"
    grant "$web_sp" "$role_id" "$server_id"
    grant "$web_sp" "Website Contributor" "$(jq -er '.[0]' <<<"$sites")"
    ;;
  *) fail "Expected one demo web app and SQL server after provisioning; inspect before granting access" ;;
esac

set_variable() {
  [[ -n $3 && $3 != null ]] || fail "Missing $2"
  gh variable set "$2" --repo "$repo" --env "$1" --body "$3"
}
for env in movies-infra movies-release; do
  set_variable "$env" AZURE_TENANT_ID "$tenant"
  set_variable "$env" AZURE_SUBSCRIPTION_ID "$subscription"
  set_variable "$env" MOVIES_RESOURCE_GROUP "$group"
  set_variable "$env" API_CLIENT_ID "$api_id"
done
set_variable movies-infra INFRA_CLIENT_ID "$(jq -r .clientId <<<"$infra")"
set_variable movies-infra BOOTSTRAP_OBJECT_ID "$(jq -r .principalId <<<"$bootstrap")"
set_variable movies-release BOOTSTRAP_CLIENT_ID "$(jq -r .clientId <<<"$bootstrap")"
set_variable movies-release MIGRATION_CLIENT_ID "$(jq -r .clientId <<<"$migration")"
set_variable movies-release WEB_CLIENT_ID "$(jq -r .clientId <<<"$web")"
echo "Demo variables configured. See infra/README.md for release instructions."
