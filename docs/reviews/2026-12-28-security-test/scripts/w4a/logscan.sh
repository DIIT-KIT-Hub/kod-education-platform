#!/bin/bash
# Part 5: counts of what must not be in a log, in the containers' output and the log files; never a value. The stack's own secrets are compared by content.
cd /root/odc/deploy/stack; S=/tmp/w4a-scan; mkdir -p $S; chmod 700 $S
for s in proxy web auth worker processing db rabbitmq valkey clamd freshclam; do docker compose logs --no-log-prefix $s > $S/$s.out 2>&1; done
for s in web auth worker processing; do docker compose exec -T $s sh -c 'cat $(find / -xdev -path "*logs*" -name "*.log" 2>/dev/null) $(find /var/log /var/lib/odc -name "*.log" 2>/dev/null)' > $S/$s.file 2>/dev/null; done
# every secret of the stack as a fixed string (values of at least 12 characters, keys by one inner line)
find /root/odc-state/secrets /root/odc-state/tls -type f ! -name '*.crt' ! -name '*.pfx' | while read -r f; do awk 'length($0)>=12 && !/^-----/ {print; n++} n>=3 {exit}' "$f"; done | sort -u > $S/secrets
# connection strings also by the password alone
grep -ohiP '(?<=password=)[^;,]{8,}' $S/secrets >> $S/secrets; echo "secrets compared: $(wc -l < $S/secrets)"
printf '%-18s %9s %8s %9s %8s %6s %7s %7s\n' log lines secrets Password= Bearer eyJ e-mail odc.local
for f in $S/*.out $S/*.file; do printf '%-18s %9s %8s %9s %8s %6s %7s %7s\n' $(basename $f) $(wc -l < $f) $(grep -acFf $S/secrets $f) $(grep -aciE 'password=[^*]' $f) $(grep -ac 'Bearer ' $f) $(grep -ac 'eyJ' $f) $(grep -aE '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[a-z]{2,}' $f | grep -avc '@odc.local') $(grep -ac '@odc.local' $f); done
echo "kinds of the lines with an address:"; grep -ahE '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[a-z]{2,}' $S/*.out $S/*.file | sed -E 's/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+/<address>/g; s/[0-9a-f-]{8,}/#/g; s/[0-9]+/N/g' | cut -c1-150 | sort | uniq -c | sort -rn | head -8
echo "database: applications"; grep -aoE 'application_name=[^ ]+' $S/db.out | sort | uniq -c | sort -rn | head -12; echo "statement text: $(grep -acE 'STATEMENT:|statement: ' $S/db.out)"; grep -aE 'STATEMENT:|statement: ' $S/db.out | sed -E "s/'[^']*'/'…'/g; s/[0-9a-f-]{12,}/#/g" | cut -c1-170 | sort | uniq -c | sort -rn | head -6
echo "severities of the database: $(grep -aoE '(ERROR|FATAL|PANIC|WARNING):' $S/db.out | sort | uniq -c | tr '\n' ' ')"; grep -aE '(ERROR|FATAL|PANIC):' $S/db.out | sed -E 's/^.*(ERROR|FATAL|PANIC):/\1:/; s/"[^"]*"/"…"/g; s/[0-9]+/N/g' | cut -c1-120 | sort | uniq -c | sort -rn | head -8
rm -rf $S
