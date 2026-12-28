#!/bin/bash
# The chains of every trail, verified whole by the operator's command.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
docker compose run --rm migrate audit-verify --all > /tmp/w4a-v 2>&1; echo "audit-verify --all: exit $?"; grep -vE "Container|INF" /tmp/w4a-v | cut -c1-170 | tail -12; rm /tmp/w4a-v
