#!/bin/bash
# Classify log hits WITHOUT revealing secrets: mask emails + long hex/base64 runs, show message context.
set +e
mask() { sed -E -e 's/[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}/<EMAIL>/gi' -e 's/[A-Za-z0-9_-]{24,}/<LONGTOKEN>/g'; }

echo "===== web log: the @example.org line(s), masked context ====="
grep -rhIE --include='*.log' '[a-z0-9._%+-]+@[a-z0-9.-]+\.(org|com|net|gov|ua)' /var/lib/docker/volumes/odc-stack_logs-web/_data 2>/dev/null | mask | sort -u | head -5

echo; echo "===== auth log: 'Authorization' context (masked) ====="
grep -rhI --include='*.log' 'Authorization' /var/lib/docker/volumes/odc-stack_logs-auth/_data 2>/dev/null | mask | head -3

echo; echo "===== web log: 'Authorization' context (masked) ====="
grep -rhI --include='*.log' 'Authorization' /var/lib/docker/volumes/odc-stack_logs-web/_data 2>/dev/null | mask | head -3

echo; echo "===== auth log: a 'password' line (masked) to show it is a message, not a value ====="
grep -rhI --include='*.log' 'password' /var/lib/docker/volumes/odc-stack_logs-auth/_data 2>/dev/null | mask | head -3

echo; echo "===== check for actual Bearer/cookie VALUES anywhere (should be none) ====="
grep -rhIoE --include='*.log' '(Bearer [A-Za-z0-9._-]+|__Host-Http-odc\.[a-z]+=[^"; ]+|odc_pat_[A-Za-z0-9]+)' /var/lib/docker/volumes/odc-stack_logs-* 2>/dev/null | mask | head -5
echo "(empty above = none)"

echo; echo "===== is the printed-copy code masked in logs? look for /verify/ and /api/v1/verification/ lines ====="
grep -rhIoE --include='*.log' '/(verify|api/v1/verification)/[^"\\ ]{0,30}' /var/lib/docker/volumes/odc-stack_logs-* 2>/dev/null | head -5
echo "(expect *** after the path, if any)"
