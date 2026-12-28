#!/bin/bash
cd /root/odc/deploy/stack || exit 1
echo "== web recent health/degraded-related log lines"
docker compose logs --since 10m web 2>&1 | grep -iE 'degrad|unhealthy|trust|backup|scan|signature|clock|readiness|health' | tail -40
echo "== ReadinessReport source names"
