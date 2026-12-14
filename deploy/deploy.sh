#!/usr/bin/env bash
# Runs on the server, from the Deploy workflow: pulls the chosen images, migrates the database, then replaces the
# API and the client and waits until both are healthy. Safe to run again with the same tags.
#   API_TAG=sha-abc1234 CLIENT_TAG=sha-def5678 ./deploy.sh
#
# The demo server (docs/demo.md) is told apart by its .env, whose COMPOSE_FILE adds docker-compose.demo.yml. There the
# lead's clean copy is put back before migrating and saved again after, so a reset never brings back an old schema.
set -euo pipefail
cd "$(dirname "$0")"

: "${API_TAG:?}" "${CLIENT_TAG:?}"
export API_TAG CLIENT_TAG
# production's .env names no compose file: the production stack alone
grep -q '^COMPOSE_FILE=' .env 2>/dev/null || export COMPOSE_FILE=docker-compose.prod.yml
compose=(docker compose)
services=$("${compose[@]}" config --services)
demo=false
if grep -qx demo-reset <<< "$services"; then demo=true; fi
# no Caddy on a shared server, whose own nginx holds ports 80 and 443 (docker-compose.host-proxy.yml)
caddy=false
if grep -qx caddy <<< "$services"; then caddy=true; fi

echo "Deploying API ${API_TAG}, client ${CLIENT_TAG}$($demo && echo " to the demo server")"
"${compose[@]}" pull db api web
if $caddy; then "${compose[@]}" pull caddy; fi
if $demo; then "${compose[@]}" pull mailpit demo-reset; fi
"${compose[@]}" --profile migrate pull migrations
"${compose[@]}" up -d --wait db
# The API's own database user, with data rights only (created once, kept in step with .env)
"${compose[@]}" exec -T db bash -s < api-db-user.sh
if $demo; then
  # the lead's clean copy first (nothing to put back before a lead is loaded), so it is the one migrated
  "${compose[@]}" stop demo-reset || true
  "${compose[@]}" run --rm demo-reset restore || echo "No clean copy to restore yet"
fi
"${compose[@]}" --profile migrate run --rm migrations
if $demo; then
  "${compose[@]}" run --rm demo-reset save
fi
"${compose[@]}" up -d --wait --wait-timeout 180 api web
if $demo; then "${compose[@]}" up -d mailpit demo-reset; fi
if $caddy; then
  "${compose[@]}" up -d caddy
  # Caddy reads its file only when it starts: reload it, so a changed Caddyfile applies (restart it if it isn't
  # answering yet because it was just recreated)
  "${compose[@]}" exec -T caddy caddy reload --config /etc/caddy/Caddyfile || "${compose[@]}" restart caddy
fi
"${compose[@]}" ps
# What runs now, for commands run by hand on the server (docs/server-setup.md) and backup.sh.
printf 'API_TAG=%s
CLIENT_TAG=%s
' "$API_TAG" "$CLIENT_TAG" > deployed.env
echo "Deployed API ${API_TAG}, client ${CLIENT_TAG}"
