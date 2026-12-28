#!/bin/bash
# Runs one probe of stream s3b inside WSL. usage: r.sh PROBE.mjs [ARGS]
here="$(dirname "$(readlink -f "$0")")"
script="$1"; shift
exec bash /mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh /root/pen-state/s3b "$here/$script" "$@"
