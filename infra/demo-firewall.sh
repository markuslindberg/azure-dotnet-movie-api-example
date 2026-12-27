#!/usr/bin/env bash
set -euo pipefail

fail() { echo "::error::$*" >&2; exit 1; }
[[ ${TARGET:-} == demo && ${SQL_SERVER:-} =~ ^sql-movies-[a-z0-9]{13}$ ]] ||
  fail "Expected a demo SQL server"
server=(-g "${RG:?}" -s "$SQL_SERVER")

list() {
  az sql server firewall-rule list "${server[@]}" -o json | jq -ce 'select(type == "array")'
}

allow() {
  az sql server firewall-rule create "${server[@]}" -n "$1" \
    --start-ip-address "$2" --end-ip-address "$2" -o none
}

remove() {
  echo "Removing $1 from $SQL_SERVER"
  az sql server firewall-rule delete "${server[@]}" -n "$1" -o none
}

validate_ip() {
  jq -en --arg ip "$1" '$ip != "0.0.0.0" and ($ip | test("^([0-9]{1,3}\\.){3}[0-9]{1,3}$"))
    and ($ip | split(".") | all(.[]; (tonumber < 256 and . == (tonumber | tostring))))' \
    >/dev/null || fail "Expected a single nonzero IPv4 address"
}

case ${1:-} in
  app)
    [[ ${APP_IPS:?} != *, ]] || fail "Incomplete App Service address list"
    IFS=, read -ra ips <<< "$APP_IPS"
    for ip in "${ips[@]}"; do validate_ip "$ip"; done
    rules=$(list)
    for ip in "${ips[@]}"; do
      name="movies-app-${ip//./-}"
      if ! jq -e --arg name "$name" --arg ip "$ip" \
        'any(.[]; .name == $name and .startIpAddress == $ip and .endIpAddress == $ip)' \
        <<< "$rules" >/dev/null; then
        allow "$name" "$ip"
      fi
    done
    stale=$(jq -r --arg ips "$APP_IPS" '.[] | .name | select(test("^movies-app-([0-9]{1,3}-){3}[0-9]{1,3}$"))
      | select(. as $name | $ips | split(",") | all(.[]; "movies-app-" + gsub("\\."; "-") != $name))' <<< "$rules")
    for name in $stale; do remove "$name"; done
    ;;
  open|close)
    [[ ${GITHUB_RUN_ID:?} =~ ^[0-9]+$ && ${GITHUB_RUN_ATTEMPT:?} =~ ^[0-9]+$ ]] || fail "Invalid run ID"
    name="movies-runner-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
    rules=$(list)
    if [[ $1 == open ]]; then
      # Releases are serialized, so any prior runner rule is abandoned.
      stale=$(jq -r '.[].name | select(test("^movies-runner-[0-9]+-[0-9]+$"))' <<< "$rules")
      for old in $stale; do remove "$old"; done
      ip=$(curl -4fsS --max-time 10 --retry 2 https://api.ipify.org)
      validate_ip "$ip"
      echo "Opening $name on $SQL_SERVER"
      allow "$name" "$ip"
    else
      if jq -e --arg name "$name" 'any(.[]; .name == $name)' <<< "$rules" >/dev/null; then
        remove "$name"
      fi
      remaining=$(list)
      jq -e --arg name "$name" 'all(.[]; .name != $name)' <<< "$remaining" >/dev/null ||
        fail "Check $SQL_SERVER manually: $name still exists"
    fi
    ;;
  *) fail "Expected app, open or close" ;;
esac
