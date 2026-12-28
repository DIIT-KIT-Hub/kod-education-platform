#!/bin/bash
# Does the Docker host itself answer a container at the gateway address of each of its networks?
# No listener is started: "refused" is a reset sent by the host's own TCP stack (the host is reachable), "timeout" means filtered.
cd /root/odc/deploy/stack || exit 1
for s in processing web auth worker clamd rabbitmq; do
  id=$(docker compose ps -q "$s")
  for n in $(docker inspect --format '{{range $k,$v := .NetworkSettings.Networks}}{{$k}} {{end}}' "$id"); do
    gw=$(docker network inspect --format '{{range .IPAM.Config}}{{.Gateway}}{{end}}' "$n")
    out2=$(timeout 6 docker exec "$id" timeout 3 bash -c "exec 3<>/dev/tcp/$gw/39999" 2>&1 | grep -oiE 'refused|unreachable|timed out|not found' | head -1)
    echo "$s via $n ($gw:39999): ${out2:-timeout/other}"
  done
done
