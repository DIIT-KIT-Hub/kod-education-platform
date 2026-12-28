#!/bin/bash
# The corrected script of the repository: whole after every step also after a cut at any late step; edge without a way out; a foreign ACCEPT.
export SH=/mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/deploy/stack/stack-egress.sh
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
sha256sum $SH | cut -c1-12; sh $SH apply | tail -4; chk; mkdir -p $T/step
cat > $T/step/iptables <<'X'
#!/bin/bash
/usr/sbin/iptables "$@"; r=$?; S=$(/usr/sbin/iptables-save -t filter)
a=n; for c in $(grep -oP '^-A DOCKER-USER -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULL ] && a=y; done
b=n; for c in $(grep -oP '^-A INPUT -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULLH ] && b=y; done
echo "$a$b $*" >> $OUT; exit $r
X
chmod +x $T/step/iptables; export FULL=$(iptables -S ODC-EGRESS | grep -c REJECT) FULLH=$(iptables -S ODC-EGRESS-HOST | grep -c REJECT) OUT=$T/steps
for at in "-I INPUT 1" "-F ODC-EGRESS$" "-F ODC-EGRESS-HOST$" "-E ODC-EGRESS-NEW" "-E ODC-EGRESS-HOST-NEW"; do
  AT="$at" WAIT= PATH=$T/bin:$PATH sh $SH apply >/dev/null 2>&1; : > $OUT; PATH=$T/step:$PATH sh $SH apply >/dev/null 2>&1
  echo "cut at $at, then applied: exit $?; states $(cut -d' ' -f1 $OUT | sort | uniq -c | tr '\n' ' ')"; done 2>/dev/null
rm -rf $T/step; for x in odc-stack_edge odc-stack_egress-forward; do echo $x; reach $x 203.0.113.9:443; done
iptables -I INPUT 1 -i w4a-none -j ACCEPT; chk; iptables -D INPUT -i w4a-none -j ACCEPT; chk
curl -s -o /dev/null --cacert /root/odc-state/ca/site-ca.crt -w 'site %{http_code}\n' https://cabinet.test/
