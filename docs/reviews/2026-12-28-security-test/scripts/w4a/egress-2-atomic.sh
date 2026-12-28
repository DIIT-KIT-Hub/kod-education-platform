#!/bin/bash
# "apply" again and again, cut off at each step, a network made later, a chain of Docker emptied, "remove". Ends applied.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
listen; E=odc-stack_edge; A=odc-stack_egress-av; GE=$(gw $E):18999; GA=$(gw $A):18999
sh $SH apply >/dev/null; chk
echo "== 20 times apply under a loop"; watch; t=$(date +%s); for i in $(seq 20); do sh $SH apply >/dev/null || echo "apply $i failed"; done; echo "   20 applies in $(( $(date +%s)-t ))s"; unwatch; chk
for at in "-N ODC-EGRESS-HOST-NEW" "-I DOCKER-USER 1" "-I INPUT 1" "-F ODC-EGRESS$" "-X ODC-EGRESS-HOST$" "-E ODC-EGRESS-NEW" "-E ODC-EGRESS-HOST-NEW"; do
  sh $SH remove >/dev/null; sh $SH apply >/dev/null
  echo "== apply killed at: iptables $at"; applyat "$at" ""; jumps; reach $E $GE; reach $A $GA example.com:80; chk
  watch; echo "   applied again:"; sh $SH apply >/dev/null 2>&1; echo "   exit $?"; unwatch; chk
done
echo "== a network made after apply"; docker network create --label com.docker.compose.project=odc-stack w4a-late >/dev/null; G=$(gw w4a-late):18999; reach w4a-late $G; chk; sh $SH apply >/dev/null 2>&1; reach w4a-late $G; chk; docker network rm w4a-late >/dev/null; chk
echo "== DOCKER-USER emptied, as a restart of Docker may do"; iptables -F DOCKER-USER; chk; reach $A example.com:80; sh $SH apply >/dev/null; chk
echo "== an ACCEPT put before the rules"; iptables -I INPUT 1 -i "$(ip -o -4 addr | grep -F " $(gw $E)/" | awk '{print $2}')" -j ACCEPT; reach $E $GE; chk; iptables -D INPUT 1; reach $E $GE
echo "== remove"; sh $SH remove; echo "   left: $(iptables -S | grep -c ODC-EGRESS)"; chk; sh $SH apply >/dev/null; chk; jumps
ps -p 1 -o comm=; systemd-analyze verify /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/deploy/stack/odc-stack-egress.service 2>&1 | tail -5
