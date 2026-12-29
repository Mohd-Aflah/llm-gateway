#!/bin/bash
# Starts the real server, opens the dashboard and sends one request. Run it from the main folder after both builds.
set -euo pipefail
export GATEWAY_ADMIN_KEY=smoke-test-admin-key
address=http://127.0.0.1:5080
folder=$(mktemp -d)

dotnet run --no-build --project src/Gateway.Server -- \
  --Gateway:Database="$folder/gateway.db" --Gateway:Dashboard="$PWD/web/dist" &
server=$!
trap 'kill $server; rm -r "$folder"' EXIT
curl -s --retry 30 --retry-connrefused --retry-delay 1 -o /dev/null "$address/health"

curl -sf "$address/" | grep -q '<title>LLM Gateway</title>'
app='{"name":"Smoke test","dailyBudget":1,"requestsPerMinute":60,"burst":5,"models":["fast"]}'
key=$(curl -sf -H "Authorization: Bearer $GATEWAY_ADMIN_KEY" -d "$app" "$address/admin/apps" | grep -o 'gw_[A-Za-z0-9_-]*')
question='{"model":"fast","messages":[{"role":"user","content":"Hello"}]}'
curl -sf -H "Authorization: Bearer $key" -d "$question" "$address/v1/chat" | grep 'simulated reply'
