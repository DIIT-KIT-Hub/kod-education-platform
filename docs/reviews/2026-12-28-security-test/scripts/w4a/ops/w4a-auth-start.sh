#!/bin/bash
cd /root/odc/deploy/stack || exit 1
start=$(date +%s)
docker compose start auth >/dev/null 2>&1
# wait for web readiness auth-server component to clear, polling the back-channel via a renewal
for i in $(seq 1 60); do
  sleep 2
  st=$(docker compose ps auth --format '{{.Health}}')
  if [ "$st" = healthy ]; then echo "auth healthy after $(( $(date +%s)-start ))s"; break; fi
done
docker compose ps --format '{{.Service}} {{.State}} {{.Health}}' | grep -E 'auth|web|proxy'
