#!/bin/bash
# Deterministic: after every call of iptables that "apply" makes, is a whole pair of chains in force?
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
mkdir -p $T/step; cat > $T/step/iptables <<'X'
#!/bin/bash
/usr/sbin/iptables "$@"; r=$?
S=$(/usr/sbin/iptables-save -t filter)
ok=""; for c in $(grep -oP '^-A DOCKER-USER -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULL ] && ok=y; done
oh=""; for c in $(grep -oP '^-A INPUT -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULLH ] && oh=y; done
echo "${ok:-n}${oh:-n} $*" >> $OUT; exit $r
X
chmod +x $T/step/iptables; sh $SH remove >/dev/null; sh $SH apply >/dev/null
export FULL=$(iptables -S ODC-EGRESS | grep -c REJECT) FULLH=$(iptables -S ODC-EGRESS-HOST | grep -c REJECT) OUT=$T/steps; echo "whole: $FULL and $FULLH refusals"
run(){ : > $OUT; PATH=$T/step:$PATH sh $SH apply >/dev/null 2>&1; echo "$1: exit $?, $(wc -l < $OUT) calls, by state (ways out, machine): $(cut -d' ' -f1 $OUT | sort | uniq -c | tr '\n' ' ')"; grep -v "^yy" $OUT | sed -n '1p;$p' | sed 's/^/   not whole after: /'; }
run "second apply"; applyat "-F ODC-EGRESS$" "" 2>/dev/null; jumps; run "apply after one cut off at the drop of the old rules"; chk; rm -rf $T/step
