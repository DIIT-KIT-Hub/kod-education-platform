#!/bin/bash
cd /root/odc/deploy/stack || exit 1
thr="${1:-90}"
pending() { printf '%s' "select count(*) from outbox_messages where processed_at is null and dead_at is null;" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc_org_org -At -f -' 2>/dev/null; }
docker compose start worker >/dev/null 2>&1
echo "worker started $(date +%T), pending=$(pending)"
kills=0
for i in $(seq 1 200); do
  p=$(pending)
  if [ -n "$p" ] && [ "$p" -lt "$thr" ] 2>/dev/null && [ "$kills" -lt 1 ]; then
    cid="$(docker compose ps -q worker)"; hp="$(docker inspect "$cid" --format '{{.State.Pid}}' 2>/dev/null)"
    if kill -9 "$hp" 2>/dev/null; then echo "  killed worker mid-drain at pending=$p ($(date +%T))"; kills=$((kills+1)); fi
  fi
  [ "$p" = 0 ] && { echo "  drained to 0 at iter $i ($(date +%T))"; break; }
  sleep 0.15
done
echo "pending final=$(pending)"
for i in $(seq 1 60); do [ "$(docker compose ps worker --format '{{.Health}}')" = healthy ] && { echo "worker healthy restarts=$(docker inspect $(docker compose ps -q worker) --format '{{.RestartCount}}')"; break; }; sleep 2; done
echo "pending after healthy=$(pending)"
