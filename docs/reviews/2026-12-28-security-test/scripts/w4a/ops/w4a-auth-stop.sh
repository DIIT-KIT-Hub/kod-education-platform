#!/bin/bash
cd /root/odc/deploy/stack || exit 1
echo "=== stopping auth ==="; date +%T
docker compose stop auth 2>&1 | tail -1
docker compose ps --format '{{.Service}} {{.State}} {{.Health}}' | grep -E 'auth|web'
