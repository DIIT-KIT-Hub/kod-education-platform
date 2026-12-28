#!/bin/bash
set +e
cd /root/odc/deploy/stack
echo "===== operator command root-refusal (ODC_ALLOW_ROOT) : run migrate as root, expect exit 2 ====="
docker compose run --rm --user 0:0 migrate audit-verify --all 2>&1 | head -8
echo "exit=${PIPESTATUS[0]}"

echo; echo "===== migrate container config (network none, user) ====="
docker inspect odc-stack-migrate-1 --format 'user={{.Config.User}} net={{.HostConfig.NetworkMode}} ro={{.HostConfig.ReadonlyRootfs}} caps_drop={{.HostConfig.CapDrop}}' 2>&1

echo; echo "===== LOG secret/PII scan across process log volumes (masked counts) ====="
for v in logs-auth logs-web logs-worker logs-processing logs-operator; do
  d="/var/lib/docker/volumes/odc-stack_$v/_data"
  [ -d "$d" ] || { echo "$v: (no volume)"; continue; }
  echo "--- $v ($(find "$d" -type f | wc -l) files, $(du -sh "$d" 2>/dev/null | cut -f1)) ---"
  # sensitive tokens
  for pat in 'password' 'Bearer ' 'odc_pat_' 'odc_scim_' 'Set-Cookie' '__Host-Http-odc' 'Authorization' 'PRIVATE KEY' 'ConnectionString' 'Password='; do
    n=$(grep -riI --include='*.log' -o "$pat" "$d" 2>/dev/null | wc -l)
    [ "$n" -gt 0 ] && echo "  HIT pat='$pat' count=$n"
  done
  # email addresses (the guide says none in logs): count @-local@domain patterns
  ne=$(grep -rhoiE --include='*.log' '[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}' "$d" 2>/dev/null | grep -vE '@(odc\.local|cabinet\.test|rabbitmq|valkey|processing|auth|localhost)' | sort -u | wc -l)
  echo "  distinct non-infra email-like strings: $ne"
done

echo; echo "===== sample: show one masked email-like hit if any (first 3, masked) ====="
for v in logs-auth logs-web logs-worker; do
  d="/var/lib/docker/volumes/odc-stack_$v/_data"
  grep -rhoiE --include='*.log' '[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}' "$d" 2>/dev/null | sort -u | \
    sed -E 's/^(.).*(@.*)$/\1***\2/' | head -3 | sed "s/^/  $v: /"
done
