#!/bin/bash
set +e
cd /root/odc/deploy/stack
echo "=== container -> networks(ip) ==="
for c in $(docker ps --format '{{.Names}}' | sort); do
  echo -n "$c: "
  docker inspect "$c" --format '{{range $k,$v := .NetworkSettings.Networks}}{{$k}}={{$v.IPAddress}} {{end}}'
done
echo
echo "=== network -> members, internal flag, subnet ==="
for n in $(docker network ls --format '{{.Name}}' | grep '^odc-stack_' | sort); do
  internal=$(docker network inspect "$n" --format '{{.Internal}}')
  subnet=$(docker network inspect "$n" --format '{{range .IPAM.Config}}{{.Subnet}}{{end}}')
  members=$(docker network inspect "$n" --format '{{range $k,$v := .Containers}}{{$v.Name}} {{end}}')
  masq=$(docker network inspect "$n" --format '{{index .Options "com.docker.network.bridge.enable_ip_masquerade"}}')
  printf '%-32s internal=%-5s masq=%-5s subnet=%-16s members: %s\n' "$n" "$internal" "$masq" "$subnet" "$members"
done
