#!/bin/bash
# What of mine still runs, and the state of the rules.
ps -eo pid,ppid,etimes,args | grep -E "stack-egress|w4a|18999|iptables" | grep -vE "grep|mine.sh" | cut -c1-170
echo "containers beside the stack: $(docker ps -a --format '{{.Names}}' | grep -v '^odc-stack' | tr '\n' ' ')"; iptables -S | grep -E "^-(A DOCKER-USER|A INPUT|N ODC)"; sh /root/odc/deploy/stack/stack-egress.sh check; echo "check $?"
