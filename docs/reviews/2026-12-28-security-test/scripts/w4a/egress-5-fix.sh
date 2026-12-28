#!/bin/bash
# The proposed correction of W4A-03 on a copy of the script (the repository's and the stack's stay as they are).
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/egress-lib.sh
cat > $T/finish <<'X'
# Finishes what an "apply" cut off after its new rules were in force left undone: they take the names of the old ones.
# A chain a table leads to is whole, because its jump is put only once it is filled.
settle() {
    if iptables -w -C "$1" -j "$2-NEW" 2>/dev/null && ! iptables -w -C "$1" -j "$2" 2>/dev/null; then
        iptables -w -F "$2" 2>/dev/null || true
        iptables -w -X "$2" 2>/dev/null || true
        iptables -w -E "$2-NEW" "$2"
    fi
}

X
awk -v f=$T/finish '/^case "\$\{1:-\}" in/ {while ((getline l < f) > 0) print l} /^        drop "\$into" "\$into_host"/ {print "        settle DOCKER-USER \"$chain\""; print "        settle INPUT \"$host_chain\""} {print}' $SH > $T/fixed.sh
diff $SH $T/fixed.sh; sh -n $T/fixed.sh && echo "syntax ok"; mkdir -p $T/step
cat > $T/step/iptables <<'X'
#!/bin/bash
/usr/sbin/iptables "$@"; r=$?; S=$(/usr/sbin/iptables-save -t filter)
a=n; for c in $(grep -oP '^-A DOCKER-USER -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULL ] && a=y; done
b=n; for c in $(grep -oP '^-A INPUT -j \KODC\S*' <<< "$S"); do [ $(grep -c "^-A $c .*REJECT" <<< "$S") -ge $FULLH ] && b=y; done
echo "$a$b $*" >> $OUT; exit $r
X
chmod +x $T/step/iptables; export FULL=$(iptables -S ODC-EGRESS | grep -c REJECT) FULLH=$(iptables -S ODC-EGRESS-HOST | grep -c REJECT) OUT=$T/steps
for at in "-I DOCKER-USER 1" "-I INPUT 1" "-F ODC-EGRESS$" "-X ODC-EGRESS$" "-F ODC-EGRESS-HOST$" "-E ODC-EGRESS-NEW" "-E ODC-EGRESS-HOST-NEW"; do
  AT="$at" WAIT= PATH=$T/bin:$PATH sh $T/fixed.sh apply >/dev/null 2>&1; : > $OUT; PATH=$T/step:$PATH sh $T/fixed.sh apply >/dev/null 2>&1
  echo "cut at $at, then applied: exit $?; states (ways out, machine) $(cut -d' ' -f1 $OUT | sort | uniq -c | tr '\n' ' ')"; done 2>/dev/null
chk; rm -rf $T/step
