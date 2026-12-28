#!/bin/bash
# The rules before and after "apply", seen from a container in every network of the stack.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
cmp $SH /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/deploy/stack/stack-egress.sh && echo "the script of the stack is the repository's"
echo "IPv6: $(for x in $(nets); do docker network inspect $x --format '{{.Name}}={{.EnableIPv6}}'; done | tr '\n' ' ')"
which iptables; iptables --version; chk; listen
look(){ for x in $(nets); do echo " $x $1"; g=$(gw $x); reach $x $g:18999 $g:22 $g:443 $g:2375 $g:5432 dns:example.com $([[ $x == *egress* ]] && echo example.com:443) $([[ $1 == after && $x == *egress* ]] && echo example.com:22 example.com:80 169.254.169.254:80 10.0.0.1:80 192.168.1.1:80); done; }
look before; sh $SH apply; echo "apply: exit $?"; chk; look after; sh $SH show | awk '$1!=0 && NR>2 {print "   " $0}' | cut -c1-130 | head -40
