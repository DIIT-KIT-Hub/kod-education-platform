#!/bin/bash
# Runs probes one after another: run-all.sh A.mjs B.mjs
here="$(dirname "$(readlink -f "$0")")"
for p in "$@"; do echo "##### $p"; bash "$here/r.sh" "$p"; done
