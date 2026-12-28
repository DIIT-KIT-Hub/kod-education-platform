#!/bin/bash
cd /root/odc/deploy/stack || exit 1
svc="$1"
cid="$(docker compose ps -q "$svc")"
echo "pristine kill of $svc at $(date +%T)"
docker kill -s KILL "$cid" >/dev/null 2>&1
t=$(date +%s)
restarted=no
for i in $(seq 1 30); do
  sleep 2
  state="$(docker inspect "$(docker ps -a --filter name=odc-stack-$svc-1 -q)" --format '{{.State.Status}} restarts={{.RestartCount}}')"
  case "$state" in *running*) echo "  $svc running again after $(( $(date +%s)-t ))s ($state)"; restarted=yes; break;; esac
done
[ "$restarted" = no ] && echo "  $svc did NOT come back within 60s: $state"
# wait healthy
for i in $(seq 1 40); do h=$(docker compose ps "$svc" --format '{{.Health}}'); [ "$h" = healthy ] && { echo "  healthy after $(( $(date +%s)-t ))s total"; break; }; sleep 2; done
docker compose ps "$svc" --format '{{.Service}} {{.State}} {{.Health}}'
