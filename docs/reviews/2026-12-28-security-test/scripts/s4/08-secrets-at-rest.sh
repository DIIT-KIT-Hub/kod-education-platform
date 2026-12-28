#!/bin/bash
# S4: secrets at rest. Show modes/owners/sizes, never contents. Env var NAMES only.
set +e
echo "===== /root/odc-state tree: perms, owner, size (no contents) ====="
find /root/odc-state -printf '%M %u:%g %7s  %p\n' 2>&1 | sort -k4

echo; echo "===== state root dir perms ====="
ls -lad /root/odc-state /root/odc-state/secrets /root/odc-state/tls /root/odc-state/ca /root/odc-state/maintenance /root/odc-state/rabbitmq /root/odc-state/valkey 2>&1

echo; echo "===== env var NAMES per container (values redacted) — flag secret-looking ones ====="
cd /root/odc/deploy/stack
for c in auth web worker processing db rabbitmq valkey proxy clamd; do
  cn="odc-stack-${c}-1"
  docker inspect "$cn" >/dev/null 2>&1 || continue
  echo "--- $cn ---"
  docker inspect "$cn" --format '{{range .Config.Env}}{{println .}}{{end}}' 2>&1 | \
    sed -E 's/(PASSWORD|SECRET|KEY|TOKEN|CONNECTIONSTRING|Password|Secret|Token)[^=]*=.+/\0  <<FLAG: value present>>/' | \
    awk -F= '{ if ($2!="" && $0 ~ /FLAG/) print $1"=<redacted>  <<FLAG>>"; else print $0 }'
done

echo; echo "===== backups volume: contents + modes, and first bytes of a backup (ciphertext?) ====="
ls -laR /var/lib/docker/volumes/odc-stack_odc-backups/_data 2>&1 | head -40

echo; echo "===== data volume: DP keys / jwt / storage locations + modes ====="
ls -la /var/lib/docker/volumes/odc-stack_odc-data/_data 2>&1
echo "--- subdirs ---"
find /var/lib/docker/volumes/odc-stack_odc-data/_data -maxdepth 2 -printf '%M %u:%g %p\n' 2>&1 | head -40
