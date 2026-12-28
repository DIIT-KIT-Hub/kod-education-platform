#!/bin/bash
# Two services away at once.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
off(){ echo "== $* away"; docker compose stop "$@" >/dev/null 2>&1; }; on(){ docker compose start "$@" >/dev/null 2>&1; healthy "$@"; }
notes(){ q odc_org_org "select coalesce(sum(count),0) from notifications where kind='ChatMessage' and entity_id='$1' and user_id=(select id from members where email='$2')"; }
off auth valkey; n session.mjs read b; n session.mjs renew a; n negotiate.mjs b; ready web worker; on auth valkey; n session.mjs renew a; n negotiate.mjs b
off db rabbitmq; n session.mjs read b; n session.mjs renew a; ready web worker auth; on db rabbitmq; healthy web auth worker; n session.mjs read b
off worker rabbitmq; R=$(n burst-chat.mjs s.tkachuk@odc.local h.klymenko@odc.local ORG 5 | tail -1); C=$(sed 's/.*"chatId":"\([^"]*\)".*/\1/' <<<"$R"); echo "posted 5; notified before $(notes $C h.klymenko@odc.local)"
sleep 70; echo "after 70 s without both: $(notes $C h.klymenko@odc.local)"; on rabbitmq; sleep 15; echo "broker back, no worker: $(notes $C h.klymenko@odc.local)"; on worker
for i in $(seq 90); do [ "$(notes $C h.klymenko@odc.local)" -ge 5 ] && break; sleep 1; done; echo "worker back: $(notes $C h.klymenko@odc.local) after ${i}s"
off clamd processing; n upload.mjs a image 1 two; n session.mjs read b; ready web; on clamd processing; n upload.mjs a image 1 back
