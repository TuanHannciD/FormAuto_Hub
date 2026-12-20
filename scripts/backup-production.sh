#!/usr/bin/env bash

set -Eeuo pipefail
umask 077

: "${DEPLOY_PATH:?Set the existing FormAuto Hub deployment directory}"
: "${APP_DB:?Set the confirmed FormAuto Hub SQL database name}"
: "${BACKUP_ROOT:?Set the private backup staging directory}"
: "${BACKUP_DESTINATION:?Set the approved backup directory}"
: "${BACKUP_RECIPIENT:?Set the full fingerprint of the backup encryption public key}"
backup_storage="${BACKUP_STORAGE:-mounted}"

if [[ ! "$APP_DB" =~ ^[A-Za-z0-9_]{1,128}$ ]] ||
   [[ ! "$BACKUP_RECIPIENT" =~ ^[A-Fa-f0-9]{40}$ ]] ||
   [[ "$DEPLOY_PATH" != /* || "$BACKUP_ROOT" != /* || "$BACKUP_DESTINATION" != /* ]]; then
  echo "Invalid backup configuration." >&2
  exit 1
fi

if [[ ! -d "$BACKUP_ROOT" || ! -O "$BACKUP_ROOT" || "$(stat -c '%a' "$BACKUP_ROOT")" != 700 ]]; then
  echo "Backup staging must be an existing owner-only directory." >&2
  exit 1
fi

check_backup_destination() {
  case "$backup_storage" in
    vps)
      if [[ ! -d "$BACKUP_DESTINATION" || -L "$BACKUP_DESTINATION" || ! -O "$BACKUP_DESTINATION" ||
            "$(stat -c '%a' "$BACKUP_DESTINATION")" != 700 || ! -w "$BACKUP_DESTINATION" ]]; then
        echo "VPS backup destination must be a writable owner-only directory." >&2
        return 1
      fi
      ;;
    mounted)
      if ! mountpoint -q "$BACKUP_DESTINATION"; then
        echo "The external backup destination is not mounted." >&2
        return 1
      fi
      ;;
    *)
      echo "Invalid backup storage mode. Use vps or mounted." >&2
      return 1
      ;;
  esac
}

check_backup_destination

exec 9>"$DEPLOY_PATH/.deploy/backup.lock"
if ! flock -n 9; then
  echo "A FormAuto backup is already in progress." >&2
  exit 1
fi

compose=(docker compose --project-directory "$DEPLOY_PATH" -f "$DEPLOY_PATH/docker-compose.prod.yml")
api="$("${compose[@]}" ps -q formauto-api)"
sql="$("${compose[@]}" ps -q formauto-sql)"
if [[ -z "$api" || -z "$sql" ]]; then
  echo "Backup requires the running FormAuto API and SQL services." >&2
  exit 1
fi

release="$(docker inspect --format '{{index .Config.Labels "org.opencontainers.image.revision"}}' "$api")"
[[ "$release" =~ ^[a-f0-9]{40}$ ]]
staging="$(mktemp -d "$BACKUP_ROOT/fah-$(date -u +%Y%m%dT%H%M%SZ)-XXXXXXXX")"
backup_id="${staging##*/}"
sql_dir="/var/opt/mssql/backups/$backup_id"
package="$BACKUP_DESTINATION/$backup_id.tar.gz.gpg"
key_dir=/var/lib/formautohub/data-protection-keys

key_hashes() {
  docker exec "$api" sh -ec 'cd "$1"; sha256sum -- key-*.xml' sh "$key_dir"
}

sqlcmd() {
  docker exec -i -e "FAH_BACKUP_DIR=$sql_dir" -e "FAH_BACKUP_DB=$APP_DB" "$sql" sh -ec '
    umask 077
    mkdir -- "$FAH_BACKUP_DIR"
    export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
    exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -I -b -l 10 -t 300 \
      -d "$FAH_BACKUP_DB" -v "AppDb=$FAH_BACKUP_DB" "BackupFile=$FAH_BACKUP_DIR/database.bak"
  '
}

key_hashes > "$staging/key-hashes.before"
if ! sqlcmd > "$staging/sql-backup.log" 2>&1 <<'SQL'
SET NOCOUNT ON;
IF DB_NAME() <> N'$(AppDb)' THROW 51000, 'Wrong backup target', 1;
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
BACKUP DATABASE [$(AppDb)] TO DISK = N'$(BackupFile)' WITH COPY_ONLY, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = N'$(BackupFile)' WITH CHECKSUM;
SQL
then
  echo "SQL backup or native verification failed. Inspect the owner-only staging log." >&2
  exit 1
fi

docker cp "$sql:$sql_dir/database.bak" "$staging/database.bak"
mkdir "$staging/keys"
docker exec "$api" sh -ec 'cd "$1"; tar -cf - key-*.xml' sh "$key_dir" | tar -xf - -C "$staging/keys"
key_hashes > "$staging/key-hashes.after"
(cd "$staging/keys" && sha256sum -- key-*.xml) > "$staging/key-hashes.copy"

if ! cmp -s "$staging/key-hashes.before" "$staging/key-hashes.after" ||
   ! cmp -s "$staging/key-hashes.before" "$staging/key-hashes.copy"; then
  echo "The key ring changed during backup. Retry and keep the previous verified backup." >&2
  exit 1
fi

printf 'backup=%s\nrelease=%s\ndatabase=%s\ncreated_utc=%s\n' \
  "$backup_id" "$release" "$APP_DB" "$(date -u +%FT%TZ)" > "$staging/manifest.txt"
(cd "$staging" && sha256sum -- database.bak keys/key-*.xml manifest.txt sql-backup.log > SHA256SUMS)

check_backup_destination
if [[ -e "$package" || -e "$package.partial" ]]; then
  echo "This backup name already exists." >&2
  exit 1
fi

tar -czf - -C "$staging" database.bak keys manifest.txt SHA256SUMS sql-backup.log |
  gpg --no-options --batch --no-tty --trust-model always --recipient "$BACKUP_RECIPIENT" \
    --output "$package.partial" --encrypt
if [[ "$backup_storage" == vps ]]; then
  sync -f "$package.partial"
fi
mv -T --no-clobber "$package.partial" "$package"
test -s "$package"
test ! -e "$package.partial"
if [[ "$backup_storage" == vps ]]; then
  sync -f "$BACKUP_DESTINATION"
fi

# Remove only the files created and named by this successful job.
docker exec "$sql" rm -- "$sql_dir/database.bak"
docker exec "$sql" rmdir -- "$sql_dir"
rm -- "$staging/database.bak" "$staging/manifest.txt" "$staging/SHA256SUMS" \
  "$staging/sql-backup.log" "$staging/key-hashes.before" "$staging/key-hashes.after" \
  "$staging/key-hashes.copy" "$staging"/keys/key-*.xml
rmdir -- "$staging/keys" "$staging"

echo "Encrypted SQL and key ring backup exported and SQL checksum verified. Restore rehearsal remains separate."
