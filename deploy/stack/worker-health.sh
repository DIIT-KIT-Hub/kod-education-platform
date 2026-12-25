#!/bin/bash
# Asks the worker in this container whether it lives: deploy/container/healthcheck.sh for the worker's port, where nothing
# but /health answers. The image has no curl.
set -u

host="${ODC_HEALTH_HOST:-localhost}"

exec 3<>/dev/tcp/127.0.0.1/8081 || exit 1
printf 'GET /health/live HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n' "$host" >&3
IFS= read -r -t 5 status <&3 || exit 1
case "$status" in
    'HTTP/1.1 200'*) exit 0 ;;
    *)
        echo "The worker answered: ${status%$'\r'}"
        exit 1
        ;;
esac
