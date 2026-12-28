#!/bin/bash
# How long headers may trickle; 45 reads of one person at once.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
n slow-headers.mjs 150; KINDS=slots bash $W/slow.sh
