#!/bin/bash
# Part 3: gentle exhaustion, one kind after another; readiness and memory between them.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
for k in ${KINDS:-headers body idle h2 ws slots signin address}; do n session.mjs login a s.tkachuk@odc.local >/dev/null; n session.mjs login b t.petrenko@odc.local > /dev/null; n slow.mjs $k; free -m | awk 'NR==2 {print "   available " $7 " MB"}'; done; ready web auth
