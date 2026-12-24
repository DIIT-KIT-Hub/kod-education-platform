#!/bin/bash
# Asks the cabinet in this container whether it lives (/health/live), with nothing but bash: the image has no curl.
# The cabinet answers only to its own names (AllowedHosts), so the request carries one of them: ODC_HEALTH_HOST, else the
# first name of the variable AllowedHosts.
set -u

host="${ODC_HEALTH_HOST:-${AllowedHosts:-localhost}}"
host="${host%%;*}"

exec 3<>/dev/tcp/127.0.0.1/8080 || exit 1
printf 'GET /health/live HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n' "$host" >&3
IFS= read -r -t 5 status <&3 || exit 1
case "$status" in
    'HTTP/1.1 200'*) exit 0 ;;
    *)
        echo "The cabinet answered: ${status%$'\r'}"
        exit 1
        ;;
esac
