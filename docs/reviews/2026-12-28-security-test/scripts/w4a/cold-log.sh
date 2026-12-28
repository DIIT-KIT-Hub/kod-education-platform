#!/bin/bash
# What a process logs and with which code it ends when the database is not there yet (masked).
docker logs odc-stack-worker-1 --since 6m 2>&1 | grep -nE "FTL|Unhandled|SocketException|NpgsqlException|Name or service|exit|refus" | sed -E 's/(Password|password)=[^; ]*/\1=***/g' | cut -c1-200 | head -14
timeout 10 docker events --since 6m --until 0s --filter container=odc-stack-worker-1 --filter event=die --format '{{index .Actor.Attributes "exitCode"}}' | sort | uniq -c
grep -nE "Core|core" /proc/sys/kernel/core_pattern; ls -la /root/odc-state | head -3
