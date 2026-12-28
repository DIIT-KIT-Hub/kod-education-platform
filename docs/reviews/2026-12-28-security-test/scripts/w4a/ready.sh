#!/bin/bash
# Reads /health/ready and /health/live of web, auth, worker from inside each container (bash /dev/tcp; no curl in image).
cd /root/odc/deploy/stack || exit 1
probe() {
  local svc="$1" port="$2" path="$3"
  docker compose exec -T "$svc" bash -c '
    host="${ODC_HEALTH_HOST:-localhost}"
    exec 3<>/dev/tcp/127.0.0.1/'"$port"' || { echo "CONNREFUSED"; exit 1; }
    printf "GET '"$path"' HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n" "$host" >&3
    status=""; body=""
    while IFS= read -r -t 20 line <&3; do
      line="${line%$'"'"'\r'"'"'}"
      [ -z "$status" ] && status="$line"
      [ -z "$line" ] && break
    done
    IFS= read -r -t 20 body <&3
    echo "$status | $body"
  ' 2>&1 | head -1
}
svcs="$*"; [ -z "$svcs" ] && svcs="web auth worker"
for svc in $svcs; do
  if [ "$svc" = worker ]; then
    echo "worker live:  $(probe worker 8081 /health/live)"
    echo "worker ready: $(probe worker 8081 /health/ready)"
  else
    echo "$svc ready: $(probe "$svc" 8080 /health/ready)"
  fi
done
