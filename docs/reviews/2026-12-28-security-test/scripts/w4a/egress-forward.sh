#!/bin/bash
# Do packets of the networks without a rule of their way out leave the machine? Counted at the outer interface, one name-reserved target.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
OUT=$(ip route show default | awk '{print $5}'); echo "outer interface $OUT"
for x in odc-stack_egress-forward odc-stack_edge odc-stack_egress-dashboards; do docker network inspect $x --format '{{.Name}} internal={{.Internal}} {{json .Options}} containers={{len .Containers}}'
  S=$(docker network inspect $x --format '{{range .IPAM.Config}}{{.Subnet}}{{end}}')
  # a rule of our own that only counts, for a documentation address (RFC 5737) nobody has
  iptables -t mangle -I POSTROUTING -s $S -d 203.0.113.9 -o $OUT -m comment --comment w4a -j RETURN
  reach $x 203.0.113.9:80 203.0.113.9:443
  echo "   packets towards the outside with the container's own address: $(iptables -t mangle -nvxL POSTROUTING | awk '/w4a/ {print $1}')"
  iptables -t mangle -D POSTROUTING -s $S -d 203.0.113.9 -o $OUT -m comment --comment w4a -j RETURN; done; iptables -t mangle -S | grep -c w4a
