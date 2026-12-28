#!/bin/bash
# Runs a probe of this folder. usage: run.sh SCRIPT [ARGS...]
bash /mnt/c/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh /root/pen-state/s2 "$(dirname "$(readlink -f "$0")")/$1" "${@:2}"
