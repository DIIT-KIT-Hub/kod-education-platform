#!/bin/bash
# Removes what this stream left beside the stack's data: its unreadable broker messages (exactly six), sessions, temporary files.
cd /root/odc/deploy/stack; q(){ docker compose exec -T rabbitmq rabbitmqctl -q list_queues -p odc name messages 2>/dev/null | awk '$1=="odc.dead"{print $2}'; }
[ "$(q)" = 6 ] && docker compose exec -T rabbitmq rabbitmqctl purge_queue -p odc odc.dead; echo "odc.dead: $(q)"
rm -rf /root/pen-state/w4a /tmp/w4a-*; ls -d /root/pen-state/w4a /tmp/w4a-* 2>/dev/null | wc -l
docker compose ps --format '{{.Name}} {{.Health}}'; git -C /root/odc status --short deploy/stack 2>/dev/null | head -3; free -m | sed -n 2p
