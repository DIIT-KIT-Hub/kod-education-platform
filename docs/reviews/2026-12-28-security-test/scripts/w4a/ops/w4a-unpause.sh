#!/bin/bash
cd /root/odc/deploy/stack || exit 1
svc="$1"
t=$(date +%s)
docker compose unpause "$svc" >/dev/null 2>&1
for i in $(seq 1 40); do
  h=$(docker compose ps "$svc" --format '{{.Health}}')
  [ "$h" = healthy ] && { echo "$svc healthy after $(( $(date +%s)-t ))s"; break; }
  sleep 1
done
docker compose ps --format '{{.Service}} {{.State}} {{.Health}}' | grep -E "$svc|web"
