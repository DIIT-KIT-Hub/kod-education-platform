#!/bin/bash
# The stack whole again; what is left of this stream in it.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
docker compose up -d --wait >/dev/null 2>&1; echo "up -d --wait: exit $?"; healthy proxy web auth worker processing db rabbitmq valkey clamd freshclam
bash $W/mail.sh; n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local; n upload.mjs a chat 1 end; n upload.mjs a image 1 end
docker compose exec -T rabbitmq rabbitmqctl list_queues -p odc name messages 2>/dev/null | grep odc
echo "reservations: $(q odc_org_org 'select area, count(*), count(*) filter (where expires_at > now()) as in_force from storage_reservations group by 1' | tr '\n' ' ')"
for d in odc odc_org_org; do echo "$d outbox waiting and dead: $(q $d 'select count(*) filter (where processed_at is null), count(*) filter (where dead_at is not null) from outbox_messages')"; done
echo "my documents: $(q odc_org_org "select status, count(*) from documents where title like 'W4A%' group by 1" | tr '\n' ' ')"
