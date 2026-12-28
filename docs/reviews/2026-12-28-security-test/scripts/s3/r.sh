#!/bin/bash
# Runs one probe of the stream inside WSL. usage: r.sh PROBE.mjs [ARGS]
here="$(dirname "$(readlink -f "$0")")"
script="$1"; shift
exec bash /mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh /root/pen-state/s3 "$here/$script" "$@"
