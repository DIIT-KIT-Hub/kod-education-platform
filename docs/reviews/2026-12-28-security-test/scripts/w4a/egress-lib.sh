# Shared by the firewall scripts.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
SH=${SH:-/root/odc/deploy/stack/stack-egress.sh}; IMG=node:24-bookworm-slim; T=/root/pen-state/w4a/fw; mkdir -p $T/bin
nets(){ docker network ls --filter label=com.docker.compose.project=odc-stack --format '{{.Name}}' | sort; }
gw(){ docker network inspect "$1" --format '{{range .IPAM.Config}}{{.Gateway}}{{end}}'; }
reach(){ local net=$1; shift; docker run --rm --pull never --memory 256m --network "$net" -v $W/reach.mjs:/r.mjs:ro $IMG node /r.mjs "$@"; }
chk(){ sh $SH check > $T/chk 2>&1; echo "check: exit $? - $(cat $T/chk)"; }
# A listener of our own on every address of the machine, so that "open" can be told from "nobody listens".
listen(){ python3 -c 'import socket
s=socket.socket(); s.setsockopt(1,2,1); s.bind(("0.0.0.0",18999)); s.listen(64)
while 1:
  c,_=s.accept(); c.close()' & L=$!; trap 'kill $L 2>/dev/null' EXIT; sleep 0.5; }
# The real script with an iptables that kills it (or waits) at the call whose arguments match a pattern.
cat > $T/bin/iptables <<'X'
#!/bin/bash
if [[ -n "$AT" && "$*\$" == *"$AT"* ]]; then [ -n "$WAIT" ] && sleep "$WAIT" || { kill -9 $PPID; exit 1; }; fi
exec /usr/sbin/iptables "$@"
X
chmod +x $T/bin/iptables
applyat(){ AT="$1" WAIT="$2" PATH=$T/bin:$PATH sh $SH apply >/dev/null 2>&1; }
jumps(){ echo "   DOCKER-USER: $(iptables -S DOCKER-USER | grep -o 'ODC[A-Z-]*' | tr '\n' ' ') INPUT: $(iptables -S INPUT | grep -o 'ODC[A-Z-]*' | tr '\n' ' ')"; }
# Watchers: containers that try again and again until "unwatch" ends them and prints what they saw.
watch(){ docker rm -f w4a-e w4a-a >/dev/null 2>&1; docker run -d --name w4a-e --pull never --memory 256m --network odc-stack_edge -v $W/reach.mjs:/r.mjs:ro $IMG node /r.mjs loop 900 $GE >/dev/null; docker run -d --name w4a-a --pull never --memory 256m --network odc-stack_egress-av -v $W/reach.mjs:/r.mjs:ro $IMG node /r.mjs loop 900 $GA example.com:80 >/dev/null; sleep 2; }
unwatch(){ sleep 1; docker stop -t 8 w4a-e w4a-a >/dev/null; echo "   from edge: $(docker logs w4a-e 2>&1)"; echo "   from egress-av: $(docker logs w4a-a 2>&1)"; docker rm w4a-e w4a-a >/dev/null; }
