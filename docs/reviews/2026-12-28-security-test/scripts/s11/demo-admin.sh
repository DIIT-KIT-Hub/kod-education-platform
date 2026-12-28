#!/bin/bash
# Read-only: is the demo system administrator among the demo accounts that have a password and no authenticator? Prints flags only.
cd /root/odc/deploy/stack || exit 1
printf '%s' "BEGIN READ ONLY; SELECT 'sysadmin: active=' || is_active || ' password=' || (password_hash IS NOT NULL) || ' authenticator=' || two_factor_enabled FROM users WHERE email = 'sysadmin@odc.local'; COMMIT;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc -At -f -'
