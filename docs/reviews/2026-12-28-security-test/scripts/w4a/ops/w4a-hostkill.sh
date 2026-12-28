#!/bin/bash
cd /root/odc/deploy/stack || exit 1
svc="$1"
# restore if down
docker compose up -d "$svc" >/dev/null 2>&1
for i in $(seq 1 40); do [ "$(docker compose ps "$svc" --format '{{.Health}}')" = healthy ] && break; sleep 2; done
cid="$(docker compose ps -q "$svc")"
hostpid="$(docker inspect "$cid" --format '{{.State.Pid}}')"
echo "$svc pid-in-host=$hostpid; killing the main process directly (simulates a crash, not a docker command)"
kill -9 "$hostpid" 2>&1
t=$(date +%s)
for i in $(seq 1 40); do
  sleep 2
  rc=$(docker inspect "$cid" --format '{{.State.Status}} restarts={{.RestartCount}}' 2>/dev/null)
  case "$rc" in *running*) echo "  restarted after $(( $(date +%s)-t ))s ($rc)"; break;; esac
done
for i in $(seq 1 40); do [ "$(docker compose ps "$svc" --format '{{.Health}}')" = healthy ] && { echo "  healthy after $(( $(date +%s)-t ))s"; break; }; sleep 2; done
docker compose ps "$svc" --format '{{.Service}} {{.State}} {{.Health}} {{.Status}}'
