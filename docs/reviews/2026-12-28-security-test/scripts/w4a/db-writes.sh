#!/bin/bash
# The database killed and restarted while three people write, below the limits per minute, then the comparison.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local; n session.mjs login c i.lytvyn@odc.local
for how in ${HOW:-crash}; do echo "== $how in the middle of writes"; rm -f /root/pen-state/w4a/out/started
  n durable.mjs 22 dur-$how.json > /tmp/w4a-dur & until [ -f /root/pen-state/w4a/out/started ]; do sleep 0.3; done; sleep 9.4
  [ $how = crash ] && crash db || docker compose restart -t 5 db >/dev/null 2>&1; healthy db; wait; cat /tmp/w4a-dur; rm /tmp/w4a-dur
  bash $W/durable-check.sh dur-$how.json; done
