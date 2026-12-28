#!/bin/bash
set -u
mkdir -p /root/pen-state/w4a
[ -f /root/pen-state/w4a/demo-data.json ] || cp /root/pen-state/demo-data.json /root/pen-state/w4a/ 2>/dev/null || echo "no demo-data.json template"
# tool env for run.sh
cat /root/pen-state/tool.env 2>/dev/null | sed 's/=.*/=<set>/' || echo "no tool.env"
ls -la /root/pen-state/ | head
cd /root/odc/deploy/stack
echo "== COMPOSE_FILE/env"
grep -E 'COMPOSE_FILE|COMPOSE_PROFILES|COMPOSE_PROJECT' .env 2>/dev/null | sed 's/=.*/=<set>/'
echo "== ps"
docker compose ps --format '{{.Service}} {{.State}} {{.Health}}' 2>&1 | head -20
