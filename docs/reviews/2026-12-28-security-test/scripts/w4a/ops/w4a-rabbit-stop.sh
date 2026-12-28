#!/bin/bash
cd /root/odc/deploy/stack || exit 1
pending(){ printf '%s' "select count(*) from outbox_messages where processed_at is null and dead_at is null;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc_org_org -At -f -' 2>/dev/null; }
docker compose stop rabbitmq >/dev/null 2>&1; echo "rabbitmq stopped $(date +%T); pending=$(pending)"
