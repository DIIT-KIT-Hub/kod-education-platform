# Shared by the shell scripts of W4-A.
W=/mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a
RUN=/mnt/c/Users/hlib.shpuryk/AppData/Local/Temp/claude/s/952842406238/scratchpad/pentest/tools/run.sh
cd /root/odc/deploy/stack || exit 1
n(){ local s=$1; shift; bash $RUN /root/pen-state/w4a $W/$s "$@" 2>&1; }
q(){ bash $W/sql.sh "$1" "$2"; }
healthy(){ local s t; t=$(date +%s); for s in "$@"; do for i in $(seq 120); do [ "$(docker compose ps "$s" --format '{{.Health}}')" = healthy ] && break; sleep 1; done; echo "$s $(docker compose ps "$s" --format '{{.Health}}') after $(( $(date +%s)-t ))s"; done; }
crash(){ local c p; c=$(docker compose ps -q "$1"); p=$(docker inspect "$c" --format '{{.State.Pid}}'); kill -9 "$p" && echo "crashed $1 (main process killed)"; }
ready(){ bash $W/ready.sh "$@"; }
