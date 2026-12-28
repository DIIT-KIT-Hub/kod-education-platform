#!/bin/bash
cd /root/odc/deploy/stack || exit 1
docker compose start worker >/dev/null 2>&1
echo "worker started $(date +%T)"
for i in $(seq 1 18); do
  sleep 5
  q=$(docker compose exec -T rabbitmq rabbitmqctl list_queues name messages -p odc 2>/dev/null | grep -E "deliver|dead" | tr '\n' ' ')
  st=$(docker inspect $(docker compose ps -q worker) --format '{{.State.Status}} restarts={{.RestartCount}}' 2>/dev/null)
  echo "  t+$((i*5))s  $st  | $q"
  echo "$q" | grep -q "deliver	0" && echo "$q" | grep -q "dead" && { :; }
done
echo "--- worker health ---"; 
