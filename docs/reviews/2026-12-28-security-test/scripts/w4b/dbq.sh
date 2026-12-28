#!/bin/bash
# Read-only DB query helper. usage: dbq.sh DB "SQL"
set -eu
cd /root/odc/deploy/stack
printf '%s' "$2" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d '"$1"' -At -f -'
