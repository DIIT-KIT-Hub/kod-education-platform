#!/bin/bash
cd /root/odc/deploy/stack || exit 1
pending(){ printf '%s' "select count(*) from outbox_messages where processed_at is null and dead_at is null;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc_org_org -At -f -' 2>/dev/null; }
start=$(date +%s)
echo "watching dispatcher sweep deliver pending (rabbitmq down)..."
for i in $(seq 1 30); do
  p=$(pending)
  echo "  t+$(( $(date +%s)-start ))s pending=$p"
  [ "$p" = 0 ] && { echo "delivered by dispatcher sweep after $(( $(date +%s)-start ))s"; break; }
  sleep 5
done
