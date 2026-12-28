#!/bin/bash
# The operator's backup of one organization killed in the middle, then run whole. Only folders this script made are named as new.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
ls_(){ docker compose exec -T worker sh -c 'ls -1 /var/backups/odc | grep -v "^audit$"; ls -d /var/backups/odc/*/*.tmp 2>/dev/null' | sort; }
ls_ > /tmp/w4a-b0; echo "folders before: $(wc -l < /tmp/w4a-b0)"
for d in 3 4 5; do docker compose run -d --name w4a-backup migrate backup NORD >/dev/null 2>&1; sleep $d; docker kill w4a-backup >/dev/null 2>&1 && echo "killed after ${d}s" || echo "had ended before ${d}s"; docker logs w4a-backup 2>&1 | tail -1 | cut -c1-140; docker rm -f w4a-backup >/dev/null 2>&1; ls_ | comm -13 /tmp/w4a-b0 - | sed 's/^/   new: /'; done
q odc "select state, count(*) from backup_runs group by 1" 2>&1 | head -5 | sed 's/^/   runs: /'
t=$(date +%s); docker compose run --rm migrate backup NORD 2>&1 | tail -2 | cut -c1-160; echo "whole run: exit ${PIPESTATUS[0]} in $(( $(date +%s)-t ))s"; ls_ | comm -13 /tmp/w4a-b0 - | sed 's/^/   new: /'; rm /tmp/w4a-b0
