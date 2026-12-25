#!/bin/sh
# Imports the Kibana data view, saved searches and dashboard (run by the kibana-setup container).
# By hand, from the 2026 folder:  docker compose run --rm kibana-setup
set -e
KIBANA="${KIBANA_URL:-http://kibana:5601}"

echo "Importing saved objects into $KIBANA ..."
curl -fsS -X POST "$KIBANA/api/saved_objects/_import?overwrite=true" \
  -H "kbn-xsrf: true" \
  --form file=@/setup/saved-objects.ndjson
echo
echo "Done. Open http://localhost:5601 -> Discover -> data view 'Microservices logs'."
