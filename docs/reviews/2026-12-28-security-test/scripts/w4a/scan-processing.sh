#!/bin/bash
# clamd and the processing service away: one attempt per kind, several at once, what stays behind, readiness, return.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
[ -f /root/pen-state/w4a/out/jar-c.json ] || n session.mjs login c clerk@odc.local
n session.mjs login a s.tkachuk@odc.local; n session.mjs login b t.petrenko@odc.local
echo "== whole"; for k in doc chat image; do n upload.mjs $([ $k = doc ] && echo c || echo a) $k 1 whole; done
for f in stop pause; do echo "== clamd $f"; docker compose $f clamd >/dev/null 2>&1; bash $W/traces.sh clamd$f
  n upload.mjs c doc 1 clamd$f; n upload.mjs a chat 6 clamd$f; n session.mjs read b; ready web; bash $W/traces.sh clamd$f
  [ $f = stop ] && docker compose start clamd >/dev/null 2>&1 || docker compose unpause clamd >/dev/null 2>&1; healthy clamd; n upload.mjs c doc 1 back; done
for f in stop pause; do echo "== processing $f"; docker compose $f processing >/dev/null 2>&1; bash $W/traces.sh proc$f
  n upload.mjs a image 1 proc$f; n upload.mjs a image 4 proc$f; n upload.mjs a chat 1 pdf$f; n session.mjs read b; ready web worker; bash $W/traces.sh proc$f
  [ $f = stop ] && docker compose start processing >/dev/null 2>&1 || docker compose unpause processing >/dev/null 2>&1; healthy processing; n upload.mjs a image 1 back; done
