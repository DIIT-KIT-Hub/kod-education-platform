#!/bin/bash
# The authentication server paused, crashed, restarted and cut off from web: other people meanwhile, the same session afterwards.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local
echo "== pause"; docker compose pause auth >/dev/null 2>&1
n session.mjs hang a b 15; n session.mjs hang a b 45
docker compose unpause auth >/dev/null 2>&1; healthy auth; n session.mjs renew a
echo "== crash"; crash auth; n session.mjs renew a; healthy auth; n session.mjs renew a
echo "== back channel cut (web leaves auth-link)"
C=$(docker compose ps -q web); docker inspect $C --format '{{json (index .NetworkSettings.Networks "odc-stack_auth-link")}}' > /tmp/w4a-link
IP=$(grep -o '"IPAddress":"[^"]*"' /tmp/w4a-link | cut -d'"' -f4); echo "web in auth-link: $IP $(grep -o '"Aliases":[^]]*]' /tmp/w4a-link) $(grep -o '"IPAMConfig":[^}]*}' /tmp/w4a-link)"
docker network disconnect odc-stack_auth-link $C; n session.mjs renew a; n session.mjs read b
docker network connect --alias web --alias odc-stack-web-1 $(grep -q '"IPv4Address"' /tmp/w4a-link && echo --ip $IP) odc-stack_auth-link $C
docker inspect $C --format '{{json (index .NetworkSettings.Networks "odc-stack_auth-link")}}' | grep -oE '"(IPAddress|Aliases|IPAMConfig)":[^]}]*[]}]?' ; rm /tmp/w4a-link
sleep 3; n session.mjs renew a; ready web auth
