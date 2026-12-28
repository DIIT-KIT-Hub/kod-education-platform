#!/bin/bash
echo "== objects the stream recorded"; cat /root/pen-state/s3/created.txt 2>/dev/null || echo "(none)"
echo "== webhooks now in ORG (should be only the demo one, not s3-*)"
cd /root/odc/deploy/stack
printf '%s' "SELECT name FROM webhook_subscriptions ORDER BY created_at;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc_org_org -At -f -' 2>/dev/null
