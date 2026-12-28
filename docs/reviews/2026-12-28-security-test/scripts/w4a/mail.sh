#!/bin/bash
# With the rules on: an e-mail of the cabinet still reaches the folder.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
c(){ docker compose exec -T worker sh -c 'ls /var/lib/odc/mail | wc -l'; }; n session.mjs login c h.humeniuk@odc.local; n session.mjs login a s.tkachuk@odc.local; b=$(c); n mail.mjs; for i in $(seq 40); do sleep 6; [ "$(c)" -gt "$b" ] && break; done; echo "mail files: $b before, $(c) after $((i*6))s"; q odc "select count(*) from email_outbox"; sh /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/deploy/stack/stack-egress.sh check
