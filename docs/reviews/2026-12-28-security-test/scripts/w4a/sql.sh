#!/bin/bash
# Read-only SQL against a stack database. usage: sql.sh DB "SQL"
cd /root/odc/deploy/stack || exit 1
db="$1"; shift
printf '%s' "$*" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d '"$db"' -At -f -'
