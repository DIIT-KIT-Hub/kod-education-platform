#!/bin/bash
# What a refused or cut-off upload left: stored files, reservations, rows. usage: traces.sh TAG
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
echo "stored files: $(docker compose exec -T worker sh -c 'find /var/lib/odc/storage -type f | wc -l; find /var/lib/odc/storage -name "*.tmp" | wc -l' | tr '\n' ' ')(all, *.tmp) reservations: org $(q odc_org_org "select count(*) from storage_reservations") master $(q odc "select count(*) from storage_reservations"); documents [$1]: $(q odc_org_org "select count(*) from documents where title like 'W4A $1 %'"), messages [$1]: $(q odc_org_org "select count(*) from chat_messages where body like '%w4a $1%'")"
