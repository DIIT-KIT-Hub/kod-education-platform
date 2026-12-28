#!/bin/bash
# Whether a crashing process leaves its memory on a disk: the limits and the pattern only, no dump is read.
cat /proc/sys/kernel/core_pattern; for s in web worker auth; do p=$(docker inspect odc-stack-$s-1 --format '{{.State.Pid}}'); echo "$s $(grep -i core /proc/$p/limits) init=$(docker inspect odc-stack-$s-1 --format '{{.HostConfig.Init}}') filter=$(cat /proc/$p/coredump_filter)"; done
docker exec odc-stack-worker-1 sh -c 'ls -la /var/lib/odc /tmp /app 2>/dev/null | grep -iE "core|dump"' ; echo "dump files: $(find /root/odc-state /var/lib/docker/volumes /var/lib/systemd/coredump -name 'core*' -size +1M 2>/dev/null | wc -l)"
