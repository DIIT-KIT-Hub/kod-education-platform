#!/bin/bash
# From Git Bash on Windows: w.sh SCRIPT [ARGS] runs a file of this folder inside WSL (a .mjs in the browser container).
here="$(cd "$(dirname "$0")" && pwd)"; m="/mnt${here}"
case "$1" in *.sh) r="bash $m/$1 ${*:2}";; *) r="MEM=${MEM:-900m} LIMIT=${LIMIT:-540} bash $m/run-browser.sh $m/$1 ${*:2}";; esac
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash -c "$r" 2>&1 | tr -d '\0'
