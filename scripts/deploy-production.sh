#!/usr/bin/env bash

set -Eeuo pipefail

required_variables=(RELEASE_SHA DEPLOY_PATH API_IMAGE WEB_IMAGE)
for variable_name in "${required_variables[@]}"; do
  if [[ -z "${!variable_name:-}" ]]; then
    echo "Required variable is missing: $variable_name" >&2
    exit 1
  fi
done

if [[ ! "$RELEASE_SHA" =~ ^[0-9a-f]{40}$ ]]; then
  echo "RELEASE_SHA must be a full lowercase Git commit SHA." >&2
  exit 1
fi

if [[ "$DEPLOY_PATH" != /* || ! -d "$DEPLOY_PATH" ]]; then
  echo "DEPLOY_PATH must be an existing absolute directory." >&2
  exit 1
fi

if [[ "$API_IMAGE" != ghcr.io/* || "$WEB_IMAGE" != ghcr.io/* ]]; then
  echo "API_IMAGE and WEB_IMAGE must be GHCR image names." >&2
  exit 1
fi

cd "$DEPLOY_PATH"

deploy_state_dir="$DEPLOY_PATH/.deploy"
compose_file="$DEPLOY_PATH/docker-compose.prod.yml"
next_compose_file="$deploy_state_dir/docker-compose.prod.next.yml"

mkdir -p "$deploy_state_dir"

export FORMAUTO_RELEASE_TAG="$RELEASE_SHA"
export FORMAUTO_API_IMAGE="$API_IMAGE"
export FORMAUTO_WEB_IMAGE="$WEB_IMAGE"

show_failure_context() {
  local exit_code=$?
  echo "Deployment failed with exit code $exit_code." >&2
  docker compose -f "$compose_file" ps >&2 || true
  echo "Inspect bounded application logs privately on the server." >&2
  exit "$exit_code"
}

trap show_failure_context ERR

echo "Preparing FormAuto Hub release $RELEASE_SHA"

git fetch --no-tags origin main
git cat-file -e "$RELEASE_SHA^{commit}"
git show "$RELEASE_SHA:docker-compose.prod.yml" > "$next_compose_file"

candidate_compose=(docker compose --project-directory "$DEPLOY_PATH" -f "$next_compose_file")
current_compose=(docker compose --project-directory "$DEPLOY_PATH" -f "$compose_file")
key_directory=/var/lib/formautohub/data-protection-keys
certificate_compose=/etc/formauto/docker-compose.key-protection.yml
if [[ -f "$certificate_compose" ]]; then
  candidate_compose+=(-f "$certificate_compose")
  current_compose+=(-f "$certificate_compose")
fi

# Refuse a release that would switch the storage used by the running application.
api_container="$("${current_compose[@]}" ps -q formauto-api)"
sql_container="$("${current_compose[@]}" ps -q formauto-sql)"
if [[ -z "$api_container" || -z "$sql_container" ]]; then
  echo "Preflight failed: restore or bootstrap the API and SQL volumes before deploying." >&2
  exit 1
fi

key_volume="$(docker inspect --format '{{range .Mounts}}{{if and (eq .Type "volume") (eq .Destination "/var/lib/formautohub/data-protection-keys")}}{{.Name}}{{end}}{{end}}' "$api_container")"
sql_volume="$(docker inspect --format '{{range .Mounts}}{{if and (eq .Type "volume") (eq .Destination "/var/opt/mssql")}}{{.Name}}{{end}}{{end}}' "$sql_container")"

if [[ -z "$key_volume" || -z "$sql_volume" ]]; then
  echo "Preflight failed: the running API or SQL container has no expected persistent volume." >&2
  exit 1
fi

"${candidate_compose[@]}" config --format json | python3 -c '
import json
import sys

compose = json.load(sys.stdin)
key_volume, sql_volume, key_directory = sys.argv[1:]
services = compose["services"]
volumes = compose.get("volumes", {})

for service_name, destination, expected in (
    ("formauto-api", key_directory, key_volume),
    ("formauto-sql", "/var/opt/mssql", sql_volume),
):
    mounts = services[service_name].get("volumes", [])
    matches = [mount for mount in mounts if mount["target"] == destination]
    if len(matches) != 1 or matches[0]["type"] != "volume" or \
       volumes.get(matches[0]["source"], {}).get("name") != expected:
        sys.exit("Preflight failed: candidate " + service_name + " would use different storage.")

if services["formauto-api"].get("environment", {}).get("DataProtection__KeysPath") != key_directory:
    sys.exit("Preflight failed: candidate API would use a different key directory.")
' "$key_volume" "$sql_volume" "$key_directory"

# These are non-secret settings. The encryption private key stays off the VPS.
backup_config="${FORMAUTO_BACKUP_CONFIG:-$deploy_state_dir/backup.env}"
if [[ -z "${FORMAUTO_BACKUP_CONFIG:-}" && ( -e /etc/formauto/backup.env || -L /etc/formauto/backup.env ) ]]; then
  backup_config=/etc/formauto/backup.env
fi
if [[ ! -r "$backup_config" ]]; then
  echo "Preflight failed: provision the backup destination and public recipient first." >&2
  exit 1
fi
while IFS='=' read -r name value || [[ -n "$name" ]]; do
  case "$name" in
    APP_DB|BACKUP_ROOT|BACKUP_DESTINATION|BACKUP_RECIPIENT|BACKUP_STORAGE) export "$name=$value" ;;
    ''|\#*) ;;
    *) echo "Preflight failed: invalid backup settings." >&2; exit 1 ;;
  esac
done < "$backup_config"

"${candidate_compose[@]}" pull
"${candidate_compose[@]}" run --no-deps --rm -T --pull never \
  --env "FORMAUTO_EXPECTED_DATABASE=$APP_DB" --entrypoint dotnet formauto-api \
  FormAutoHub.Api.dll --verify-protected-data

git show "$RELEASE_SHA:scripts/backup-production.sh" | bash
if [[ -f "$compose_file" ]]; then
  cp "$compose_file" "$deploy_state_dir/docker-compose.prod.previous.yml"
fi
mv "$next_compose_file" "$compose_file"

"${current_compose[@]}" up -d --remove-orphans --wait --wait-timeout 180

curl --fail --silent --show-error --retry 10 --retry-delay 3 --retry-connrefused \
  http://127.0.0.1:5100/health > /dev/null
curl --fail --silent --show-error --retry 10 --retry-delay 3 --retry-connrefused \
  http://127.0.0.1:3000/ > /dev/null

"${current_compose[@]}" exec -T --env "FORMAUTO_EXPECTED_DATABASE=$APP_DB" formauto-api dotnet FormAutoHub.Api.dll --verify-protected-data

printf '%s\n' "$RELEASE_SHA" > "$deploy_state_dir/current-release"

trap - ERR
docker compose -f "$compose_file" ps
echo "Deployment completed for release $RELEASE_SHA"
