#!/bin/bash
# PostgreSQL stopped, paused, crashed and restarted in the middle of writes. usage: db-away.sh
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
free -m | sed -n 2p; q odc "show max_connections"; q odc "select application_name, state, count(*) from pg_stat_activity where application_name<>'' group by 1,2 order by 1" | tr '\n' ' '; echo
n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local; n session.mjs login c clerk@odc.local
echo "== stop"; docker compose stop db >/dev/null 2>&1; n anon.mjs; n session.mjs read b; n session.mjs renew a; n upload.mjs a doc 1 dbstop 2>&1 | head -1; ready web auth worker
docker compose start db >/dev/null 2>&1; healthy db web auth worker; n session.mjs read b; n session.mjs renew a
echo "== pause"; docker compose pause db >/dev/null 2>&1; n anon.mjs; n session.mjs read b; n session.mjs renew a; ready web
docker compose unpause db >/dev/null 2>&1; healthy db web auth worker; n session.mjs read b; n session.mjs renew a
for how in crash restart; do echo "== $how in the middle of writes"; rm -f /root/pen-state/w4a/out/started
  n durable.mjs 30 dur-$how.json > /tmp/w4a-dur & until [ -f /root/pen-state/w4a/out/started ]; do sleep 0.3; done; sleep 9
  [ $how = crash ] && crash db || docker compose restart -t 5 db >/dev/null 2>&1; healthy db; wait; cat /tmp/w4a-dur; rm /tmp/w4a-dur
  sleep 75; bash $W/durable-check.sh dur-$how.json; done
docker compose logs db --since 6m 2>&1 | grep -iE "recovery|PANIC|corrupt|redo|ready to accept" | cut -d'|' -f2 | cut -c1-140 | tail -12
ready web auth worker; docker compose ps --format '{{.Service}} {{.Health}}' | tr '\n' ' '
