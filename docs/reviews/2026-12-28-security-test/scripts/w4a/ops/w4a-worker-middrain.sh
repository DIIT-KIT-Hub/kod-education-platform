#!/bin/bash
cd /root/odc/deploy/stack || exit 1
pending() { printf '%s' "select count(*) from outbox_messages where processed_at is null and dead_at is null;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc_org_org -At -f -' 2>/dev/null; }
echo "pending before start: $(pending)"
docker compose start worker >/dev/null 2>&1
echo "worker started $(date +%T)"
killed=no
for i in $(seq 1 100); do
  p=$(pending)
  if [ "$killed" = no ] && [ -n "$p" ] && [ "$p" -lt 28 ] 2>/dev/null; then
    cid="$(docker compose ps -q worker)"; hp="$(docker inspect "$cid" --format '{{.State.Pid}}')"
    kill -9 "$hp" 2>/dev/null && echo "  host-pid killed worker mid-drain at pending=$p ($(date +%T))"
    killed=yes
  fi
  [ -n "$p" ] && [ "$p" = 0 ] && { echo "  drained to 0 at iteration $i"; break; }
  sleep 0.3
done
echo "pending after: $(pending)"
# wait worker healthy
for i in $(seq 1 60); do [ "$(docker compose ps worker --format '{{.Health}}')" = healthy ] && { echo "worker healthy ($(docker inspect $(docker compose ps -q worker) --format 'restarts={{.RestartCount}}'))"; break; }; sleep 2; done
