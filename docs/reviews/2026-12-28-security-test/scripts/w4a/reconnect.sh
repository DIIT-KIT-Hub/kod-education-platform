#!/bin/bash
# Reconnect a container to a network with a fixed IPv4 (restore exact). usage: reconnect.sh CONTAINER NET_SHORT [IP] [alias]
cd /root/odc/deploy/stack || exit 1
svc="$1"; net="odc-stack_$2"; ip="$3"; alias="${4:-$svc}"
cid="$(docker compose ps -q "$svc")"
if [ -n "$ip" ]; then
  docker network connect --ip "$ip" --alias "$alias" "$net" "$cid" && echo "reconnected $svc to $net at $ip"
else
  docker network connect --alias "$alias" "$net" "$cid" && echo "reconnected $svc to $net (dynamic ip)"
fi
docker inspect "$cid" --format '{{range $n,$e := .NetworkSettings.Networks}}{{$n}} {{$e.IPAddress}} {{$e.Aliases}}{{"\n"}}{{end}}'
