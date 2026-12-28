#!/bin/bash
# Ends my own running script by process id, nothing else. usage: stop-mine.sh SCRIPT_NAME
for p in $(pgrep -f "w4a/$1"); do [ $p = $$ ] || [ $p = $PPID ] || { [ -r /proc/$p/cmdline ] && c=$(tr '\0' ' ' < /proc/$p/cmdline); case "$c" in *stop-mine*) ;; *) echo "ending $p ${c##*/}"; kill $p;; esac; }; done
sleep 1; docker ps --format '{{.ID}} {{.Names}} {{.Command}}' --no-trunc | grep -v odc-stack | cut -c50-200; iptables -S | grep -E "^-(A DOCKER-USER|A INPUT|N ODC)"
