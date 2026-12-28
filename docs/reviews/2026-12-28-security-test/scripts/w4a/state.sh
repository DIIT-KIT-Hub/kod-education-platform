#!/bin/bash
# The state of the stack: containers, memory, readiness, firewall. Reads only.
cd /root/odc/deploy/stack || exit 1
uptime; free -m
docker compose ps --all --format '{{.Service}} {{.State}} {{.Health}} {{.Status}}'
for s in web auth; do echo "== ready $s"; docker compose exec -T $s curl -s -m 20 -H "Host: cabinet.test" -w ' [%{http_code} %{time_total}s]\n' http://127.0.0.1:8080/health/ready; done
echo "== ready worker"; docker compose exec -T worker curl -s -m 20 -H "Host: cabinet.test" -w ' [%{http_code} %{time_total}s]\n' http://127.0.0.1:8081/health/ready
