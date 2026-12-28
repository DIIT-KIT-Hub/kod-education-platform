#!/bin/bash
# Runs several scripts one after another into a log. usage: chain.sh LOG SCRIPT...
W=/mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a; L=/root/pen-state/w4a/$1; shift; : > $L
for s in "$@"; do echo "##### $s $(date +%T)" >> $L; bash $W/$s >> $L 2>&1; done; echo "##### end $(date +%T)" >> $L; docker compose -p odc-stack ps --format '{{.Service}} {{.Health}}' | tr '\n' ' ' >> $L
