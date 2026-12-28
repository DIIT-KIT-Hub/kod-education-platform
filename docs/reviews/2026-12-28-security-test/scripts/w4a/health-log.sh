#!/bin/bash
# Reads the latest per-component HealthCheck verdicts from each process's log (the status word /health/ready hides them).
cd /root/odc/deploy/stack || exit 1
since="${1:-2m}"
for svc in web auth worker; do
  echo "== $svc (since $since)"
  docker compose logs --since "$since" "$svc" 2>&1 \
    | grep -oE "Health check [a-z-]+ with status (Degraded|Unhealthy) completed[^']*'[^']*'" \
    | sed -E "s/ completed after [0-9.]+ms with message//" | tail -8
done
