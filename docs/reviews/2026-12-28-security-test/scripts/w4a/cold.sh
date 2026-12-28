#!/bin/bash
# Everything stopped, then started in wrong orders by hand; at the end "up -d --wait".
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
st(){ for s in "$@"; do docker inspect odc-stack-$s-1 --format "   $s {{.State.Status}} restarts={{.RestartCount}} exit={{.State.ExitCode}} {{if .State.Health}}{{.State.Health.Status}}{{end}}"; done; }
up(){ docker start odc-stack-$1-1 >/dev/null 2>&1 || echo "   $1 did not start"; }
one(){ echo "== order: $*"; docker compose stop >/dev/null 2>&1; for s in "$@"; do up $s; [ $s = "$1" ] && { sleep 25; st $s; docker logs odc-stack-$s-1 --since 25s 2>&1 | grep -E "FTL|CRT|ERR|refus|exit" | cut -c1-170 | tail -3; } || sleep 4; done
  n anon.mjs | grep anonymous | head -3; t=$(date +%s); docker compose up -d --wait >/tmp/w4a-up 2>&1; echo "up -d --wait: exit $? after $(( $(date +%s)-t ))s"; st web auth worker db rabbitmq valkey processing clamd proxy; n session.mjs renew a; }
n session.mjs login a s.tkachuk@odc.local
one proxy web worker valkey processing clamd rabbitmq db freshclam auth
one worker db web auth proxy clamd freshclam processing valkey rabbitmq
docker compose logs web auth worker --since 12m 2>&1 | grep -ciE "clock"
rm -f /tmp/w4a-up
