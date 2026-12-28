#!/bin/bash
# Read-only SQL against a database of the stack. usage: db.sh DATABASE < file.sql   (or: echo "SELECT …" | db.sh odc)
# The session is made read-only first, so a mistake changes nothing.
set -eu
cd /root/odc/deploy/stack
{ printf 'SET default_transaction_read_only = on;\n'; cat; } \
    | docker compose exec -T db sh -c "PGPASSWORD=\"\$(cat /run/secrets/db_superuser_password)\" psql -q -U postgres -d $1 -At -F ' | ' -f -"
