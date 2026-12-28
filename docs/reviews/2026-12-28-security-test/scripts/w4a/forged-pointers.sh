#!/bin/bash
# Valid-looking forged pointers (with "v":1), sent as odc_web while real rows wait:
# each waiting row named 10 times more, processed rows replayed, unknown rows and databases, 1000 in all or more.
W=/mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a
RUN=/mnt/c/Users/hlib.shpuryk/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh
TO="${1:?recipient}"; N=20; L=/root/pen-state/w4a/out/bodies.txt
cd /root/odc/deploy/stack || exit 1
q(){ bash $W/sql.sh "$1" "$2"; }
queues(){ docker compose exec -T rabbitmq rabbitmqctl -q list_queues name messages -p odc 2>/dev/null | grep -E 'deliver|dead' | tr '\n\t' '  '; }
ORG=$(q odc "select id from organizations where code='ORG'")
echo "before: $(queues) dead rows $(q odc_org_org "select count(*) from outbox_messages where dead_at is not null")"
docker compose stop worker >/dev/null 2>&1
R=$(bash $RUN /root/pen-state/w4a $W/burst-chat.mjs s.tkachuk@odc.local "$TO" ORG $N | tail -1); echo "$R"
CHAT=$(sed 's/.*"chatId":"\([^"]*\)".*/\1/' <<<"$R")
: > $L
q odc_org_org "select id||' '||batch from outbox_messages where processed_at is null and dead_at is null" > /tmp/w4a-wait
q odc_org_org "select id||' '||batch from outbox_messages where processed_at is not null order by occurred_at desc limit 300" > /tmp/w4a-done
echo "waiting $(wc -l </tmp/w4a-wait), processed to replay $(wc -l </tmp/w4a-done)"
p(){ echo "{\"v\":1,\"database\":\"$1\",\"batch\":\"$2\",\"messages\":[\"$3\"]}" >> $L; }
for k in 1 2 3 4 5 6 7 8 9 10; do while read -r m b; do p $ORG $b $m; done </tmp/w4a-wait; done
while read -r m b; do p $ORG $b $m; done </tmp/w4a-done
for k in $(seq 300); do p $ORG $(cat /proc/sys/kernel/random/uuid) $(cat /proc/sys/kernel/random/uuid); done
for k in $(seq 300); do p $(cat /proc/sys/kernel/random/uuid) $(cat /proc/sys/kernel/random/uuid) $(cat /proc/sys/kernel/random/uuid); done
echo "forged $(wc -l <$L)"
docker run --rm --network odc-stack_bus --memory 256m -v /root/odc-state/ca/ca.crt:/ca/ca.crt:ro -v /root/odc-state/secrets/web/Broker__Password:/pw:ro \
  -v $W/amqp-many.mjs:/m.mjs:ro -v $L:/l:ro node:24-bookworm-slim node /m.mjs odc_web /pw /l
echo "queued: $(queues)"
docker compose start worker >/dev/null 2>&1; t=$(date +%s)
for i in $(seq 60); do s="$(queues)"; case "$s" in *"deliver 0 "*) echo "drained after $(( $(date +%s)-t ))s from the start: $s"; break;; esac; sleep 1; done
sleep 2
echo "waiting rows now: $(q odc_org_org "select count(*) from outbox_messages where processed_at is null and dead_at is null")"
echo "notification rows and count (want 1|$N): $(q odc_org_org "select count(*), max(count) from notifications where kind='ChatMessage' and entity_id='$CHAT'")"
echo "dead rows: $(q odc_org_org "select count(*) from outbox_messages where dead_at is not null"); attempts over 1 in the hour: $(q odc_org_org "select count(*) from outbox_messages where attempts>1 and occurred_at>now()-interval '1 hour'")"
docker inspect "$(docker compose ps -q worker)" --format 'worker restarts={{.RestartCount}} status={{.State.Status}}'
rm -f /tmp/w4a-wait /tmp/w4a-done
