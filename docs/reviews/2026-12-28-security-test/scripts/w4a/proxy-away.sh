#!/bin/bash
# The proxy restarted and crashed under requests; its switch while the application is stopped.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local; n session.mjs login c clerk@odc.local
for how in restart crash; do n stream.mjs b 25 > /tmp/w4a-s & sleep 6; echo "== proxy $how"; [ $how = crash ] && crash proxy || docker compose restart proxy >/dev/null 2>&1; healthy proxy; wait; cat /tmp/w4a-s; done; rm /tmp/w4a-s
echo "== switch on, web and auth stopped"; S=/root/odc-state/maintenance; ls -la $S | tail -n +2; docker compose stop web auth >/dev/null 2>&1; n anon.mjs | grep anonymous; touch $S/maintenance.on
n anon.mjs; docker compose start web auth >/dev/null 2>&1; healthy web auth; rm $S/maintenance.on; ls -A $S | wc -l; n session.mjs read b; n session.mjs renew a
