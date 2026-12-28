#!/bin/bash
# The rules at the end, judged by the repository's script and by the stack's copy; nothing of mine left in the tables.
iptables -D INPUT -i w4a-none -j ACCEPT 2>/dev/null; R=/mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/deploy/stack/stack-egress.sh
cmp $R /root/odc/deploy/stack/stack-egress.sh && echo same script; for s in $R /root/odc/deploy/stack/stack-egress.sh; do sh $s check; echo "check $?"; done
iptables-save | grep -c w4a; iptables -S INPUT; iptables -S DOCKER-USER; docker network ls | grep -c w4a; docker ps -a --format '{{.Names}}' | grep -vc '^odc-stack'
ls -A /root/odc-state/maintenance | wc -l; grep "cut at" /root/pen-state/w4a/chain11.log
