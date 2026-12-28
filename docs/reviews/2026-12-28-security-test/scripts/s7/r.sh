#!/bin/bash
# usage: r.sh SCRIPT.mjs [args] - runs a probe of this stream beside the stack (run.sh of the security test).
T=/mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh
S="$(dirname "$(readlink -f "$0")")"; f="$1"; shift
exec bash "$T" /root/pen-state/s7 "$S/$f" "$@"
