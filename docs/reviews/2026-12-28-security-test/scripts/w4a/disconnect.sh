#!/bin/bash
# Disconnect a container from a network (back-channel cut etc.). usage: disconnect.sh CONTAINER NETWORK_SHORTNAME
cd /root/odc/deploy/stack || exit 1
svc="$1"; net="odc-stack_$2"
cid="$(docker compose ps -q "$svc")"
docker network disconnect "$net" "$cid" && echo "disconnected $svc from $net"
docker inspect "$cid" --format '{{range $n,$e := .NetworkSettings.Networks}}{{$n}} {{$e.IPAddress}}{{"\n"}}{{end}}'
