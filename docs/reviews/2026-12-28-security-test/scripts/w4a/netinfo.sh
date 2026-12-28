#!/bin/bash
# Records a container's network attachments (aliases + fixed IPv4) so a disconnect can be restored exactly.
cd /root/odc/deploy/stack || exit 1
svc="$1"
cid="$(docker compose ps -q "$svc")"
echo "service=$svc cid=${cid:0:12}"
docker inspect "$cid" --format '{{range $n,$e := .NetworkSettings.Networks}}{{$n}} ip={{$e.IPAddress}} aliases={{$e.Aliases}} ipamIP={{$e.IPAMConfig}}{{"\n"}}{{end}}'
