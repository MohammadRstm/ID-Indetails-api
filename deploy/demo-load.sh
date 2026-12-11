#!/usr/bin/env bash
# The demo server only (docs/demo.md, "Loading a lead"): makes the lead in ./incoming the demo's data and its reset point.
#   ./incoming/db.sql            the lead's database (demo-export-lead.ps1 makes it)
#   ./incoming/files/            its uploads (with demo/presentation.json, its presentation)
#   ./incoming/portal-content/   its client portal's files
# The data is put in, migrated to the API version that runs now, and saved as the clean copy every reset puts back.
set -euo pipefail
cd "$(dirname "$0")"

# the version that runs now, for its migrations
set -a
. ./deployed.env
set +a
compose=(docker compose)

"${compose[@]}" stop demo-reset
"${compose[@]}" run --rm demo-reset load
"${compose[@]}" --profile migrate run --rm migrations
"${compose[@]}" run --rm demo-reset save
"${compose[@]}" up -d demo-reset
# the API keeps a few answers in memory: start it afresh on the new data
"${compose[@]}" restart api
echo "Loaded. ./incoming can be emptied now: the clean copy is kept in the demo_clean volume."
