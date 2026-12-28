#!/bin/bash
# usage: sql.sh DATABASE < statements - a read-only session on the stack's database.
cd /root/odc/deploy/stack
{ echo "set default_transaction_read_only = on;"; cat; } | docker compose exec -T db sh -c "PGPASSWORD=\"\$(cat /run/secrets/db_superuser_password)\" psql -U postgres -d $1 -Atq -v ON_ERROR_STOP=1 -f -"
