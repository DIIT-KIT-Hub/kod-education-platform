#!/bin/bash
# kill -9 a service's main process, time until the container is healthy again (restart: unless-stopped).
cd /root/odc/deploy/stack || exit 1
svc="$1"
cid="$(docker compose ps -q "$svc")"
echo "killing $svc ($( date +%T ))"
docker kill -s KILL "$cid" >/dev/null 2>&1
t=$(date +%s)
for i in $(seq 1 60); do
  sleep 2
  st="$(docker compose ps "$svc" --format '{{.State}} {{.Health}}')"
  case "$st" in
    *healthy*) echo "$svc healthy after $(( $(date +%s)-t ))s"; break;;
  esac
done
docker compose ps "$svc" --format '{{.Service}} {{.State}} {{.Health}}'
