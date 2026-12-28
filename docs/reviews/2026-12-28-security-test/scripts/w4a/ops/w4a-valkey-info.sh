#!/bin/bash
cd /root/odc/deploy/stack || exit 1
echo "--- Realtime/Redis env ---"; grep -nE "Realtime__Redis|ChannelPrefix|Realtime:" compose.yaml | head
echo "--- valkey secret files (web process) ---"; ls -1 /root/odc-state/secrets/web 2>/dev/null | grep -iE "redis|realtime|valkey"
echo "--- valkey users (ACL) from inside valkey ---"; docker compose exec -T valkey sh -c 'valkey-cli -a "$(cat /run/secrets/*assword* 2>/dev/null | head -1)" ACL LIST 2>/dev/null || valkey-cli ACL LIST 2>/dev/null' 2>&1 | head
echo "--- valkey networks ---"; docker inspect "$(docker compose ps -q valkey)" -f '{{json .NetworkSettings.Networks}}' | tr ',' '\n' | grep -iE "live|IPAddress"
