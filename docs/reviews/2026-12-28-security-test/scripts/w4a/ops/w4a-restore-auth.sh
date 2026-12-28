#!/bin/bash
cd /root/odc/deploy/stack || exit 1
t=$(date +%s)
docker compose up -d auth >/dev/null 2>&1
for i in $(seq 1 40); do
  h=$(docker compose ps auth --format '{{.Health}}')
  [ "$h" = healthy ] && { echo "auth back healthy after $(( $(date +%s)-t ))s"; break; }
  sleep 2
done
docker compose ps --format '{{.Service}} {{.State}} {{.Health}}'
