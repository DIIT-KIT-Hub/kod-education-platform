#!/bin/bash
# Probe the auth back channel's mTLS from the stack network. No secrets printed.
set -u
echo "=== networks auth is attached to ==="
docker inspect odc-stack-auth-1 -f '{{json .NetworkSettings.Networks}}' | tr ',' '\n' | grep -oE '"odc-stack[^"]*"' | tr -d '"'
# Pick the back-channel network (the one the web<->auth share for 8444). Try each network the auth has.
mapfile -t NETS < <(docker inspect odc-stack-auth-1 -f '{{json .NetworkSettings.Networks}}' | tr ',' '\n' | grep -oE '"odc-stack[^"]*"' | tr -d '"')
for net in "${NETS[@]}"; do
  echo "---- via network: $net ----"
  echo "[no client cert]"
  docker run --rm --network "$net" curlimages/curl:latest \
     -sk -o /dev/null -w "  http=%{http_code}\n" --max-time 8 \
     -X POST -H 'Content-Type: application/json' -d '{}' \
     https://auth:8444/internal/v1/renewals 2>&1 | tail -3
  echo "[health path, no client cert]"
  docker run --rm --network "$net" curlimages/curl:latest \
     -sk -o /dev/null -w "  http=%{http_code}\n" --max-time 8 \
     https://auth:8444/health/live 2>&1 | tail -3
done
