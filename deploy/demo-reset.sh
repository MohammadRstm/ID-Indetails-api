#!/usr/bin/env bash
# The demo server only (docs/demo.md, "Reset"): runs in the demo-reset container (docker-compose.demo.yml), which alone
# holds the schema owner's password. It puts back the lead's clean copy: the database and the files.
#
#   loop      (the container's own command) waits for the API's reset.request (the "Reset demo" button) and the nightly
#             hour, and resets; it writes reset.status as it goes, which the button shows.
#   restore   puts the clean copy back once (deploy.sh, before migrating).
#   save      makes the database and files as they are now the clean copy (deploy.sh, after migrating; demo-load.sh).
#   load      takes a new lead's data from ./incoming (db.sql, files/, portal-content/) as the clean copy (demo-load.sh).
#
# Paths inside the container: /state (the API's Demo:StatePath), /clean (the clean copy), /data/files and
# /data/portal-content (the API's uploads and the client portal's files), /incoming (a new lead's data, read-only).
set -euo pipefail
# globs take hidden files too, and match nothing when a folder is empty
shopt -s dotglob nullglob

export MYSQL_PWD="${MYSQL_ROOT_PASSWORD:?}"
: "${MYSQL_DATABASE:?}"
STATE=/state
CLEAN=/clean
FOLDERS=(files portal-content)
# the API's user in its image ($APP_UID of the .NET images): the files must stay its own
APP_UID="${APP_UID:-1654}"
# the nightly reset, in UTC: 1 is 3 AM in Beirut in winter, 4 AM in summer
RESET_HOUR_UTC="${RESET_HOUR_UTC:-01}"

log() { echo "$(date -u +%FT%TZ) $*"; }

status() {
    printf '{"state":"%s","at":"%s"}\n' "$1" "$(date -u +%FT%TZ)" > "$STATE/reset.status.tmp"
    mv -f "$STATE/reset.status.tmp" "$STATE/reset.status"
}

mysql_db() { mysql -h db -u root --default-character-set=utf8mb4 "$@"; }

restore() {
    if [ ! -s "$CLEAN/db.sql" ]; then
        log "No clean copy yet: nothing to restore (load a lead with demo-load.sh)."
        return 1
    fi
    log "Restoring the database ${MYSQL_DATABASE}"
    # Empty it first: the dump drops and recreates only its own tables, so a table a newer migration made (a new lead
    # is older than the running version) would stay and break the migration that creates it again.
    mysql_db -N -e "SELECT CONCAT('DROP TABLE \`', table_name, '\`;') FROM information_schema.tables
        WHERE table_schema = '${MYSQL_DATABASE}'" > /tmp/drop-tables.sql
    { echo "SET FOREIGN_KEY_CHECKS = 0;"; cat /tmp/drop-tables.sql; } | mysql_db "$MYSQL_DATABASE"
    rm -f /tmp/drop-tables.sql
    mysql_db "$MYSQL_DATABASE" < "$CLEAN/db.sql"
    for folder in "${FOLDERS[@]}"; do
        log "Restoring ${folder}"
        rm -rf "/data/${folder}"/*
        if [ -d "$CLEAN/${folder}" ]; then
            cp -a "$CLEAN/${folder}/." "/data/${folder}/"
        fi
        chown -R "$APP_UID:$APP_UID" "/data/${folder}"
    done
    log "Restored"
}

save() {
    log "Saving the database ${MYSQL_DATABASE} as the clean copy"
    mysqldump -h db -u root --single-transaction --routines --no-tablespaces --default-character-set=utf8mb4 \
        "$MYSQL_DATABASE" > "$CLEAN/db.sql.tmp"
    mv -f "$CLEAN/db.sql.tmp" "$CLEAN/db.sql"
    for folder in "${FOLDERS[@]}"; do
        log "Saving ${folder}"
        rm -rf "$CLEAN/${folder}.tmp"
        mkdir -p "$CLEAN/${folder}.tmp"
        cp -a "/data/${folder}/." "$CLEAN/${folder}.tmp/"
        rm -rf "$CLEAN/${folder}"
        mv "$CLEAN/${folder}.tmp" "$CLEAN/${folder}"
    done
    log "Saved"
}

load() {
    if [ ! -s /incoming/db.sql ]; then
        echo "No /incoming/db.sql: put the lead's dump (db.sql) and its files/ and portal-content/ folders in ./incoming" >&2
        exit 1
    fi
    log "Loading the lead in ./incoming as the clean copy"
    cp -f /incoming/db.sql "$CLEAN/db.sql.tmp" && mv -f "$CLEAN/db.sql.tmp" "$CLEAN/db.sql"
    for folder in "${FOLDERS[@]}"; do
        rm -rf "$CLEAN/${folder}"
        mkdir -p "$CLEAN/${folder}"
        if [ -d "/incoming/${folder}" ]; then
            cp -a "/incoming/${folder}/." "$CLEAN/${folder}/"
        fi
    done
    restore
}

reset() {
    status running
    # in a subshell of its own, so any failing step stops it (set -e is off inside an if)
    set +e
    (set -e; restore)
    local result=$?
    set -e
    if [ "$result" -eq 0 ]; then status done; else status failed; fi
}

loop() {
    log "Waiting for resets (the button, and every night at ${RESET_HOUR_UTC}:00 UTC)"
    while true; do
        if [ -f "$STATE/reset.request" ]; then
            rm -f "$STATE/reset.request"
            log "Reset asked for"
            reset || true
        fi
        today="$(date -u +%F)"
        if [ "$(date -u +%H)" = "$RESET_HOUR_UTC" ] && [ "$(cat "$STATE/nightly" 2>/dev/null || true)" != "$today" ]; then
            echo "$today" > "$STATE/nightly"
            log "Nightly reset"
            reset || true
        fi
        sleep 2
    done
}

case "${1:-loop}" in
    loop) loop ;;
    restore) restore ;;
    save) save ;;
    load) load ;;
    *) echo "Usage: demo-reset.sh loop|restore|save|load" >&2; exit 2 ;;
esac
