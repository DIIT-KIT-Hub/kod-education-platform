#!/bin/bash
# After a restart of the machine: the stack up, the state of the rules before and after "apply".
uptime; free -m | sed -n 2p; cd /root/odc/deploy/stack; sh stack-egress.sh check; echo "check $?"
timeout 150 docker compose up -d --wait > /tmp/w4a-up 2>&1; echo "up -d --wait: exit $?"; rm -f /tmp/w4a-up; docker ps -a --format '{{.Names}} {{.Status}}'
sh stack-egress.sh apply; sh stack-egress.sh check; echo "check $?"; ls -A /root/odc-state/maintenance | wc -l; docker network ls -q --filter name=w4a | wc -l
