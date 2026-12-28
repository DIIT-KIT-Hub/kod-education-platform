#!/bin/bash
# Read-only look at the stack for stream s3b: memory, restarts, temporary files, reservations. usage: state.sh [full]
cd /root/odc/deploy/stack
q() { printf '%s' "$2" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d '"$1"' -At -f -'; }
docker stats --no-stream --format '{{.Name}} cpu={{.CPUPerc}} mem={{.MemUsage}}' | grep -E 'web|worker|processing|clamd'
for c in web worker processing clamd; do docker inspect -f '{{.Name}} restarts={{.RestartCount}} oom={{.State.OOMKilled}} started={{.State.StartedAt}} limit={{.HostConfig.Memory}} cpus={{.HostConfig.NanoCpus}} ro={{.HostConfig.ReadonlyRootfs}}' odc-stack-$c-1; done
[ "$1" = full ] || exit 0
echo "-- storage_reservations"; q odc_org_org 'select count(*), coalesce(sum(size),0) from storage_reservations;' ; q odc 'select count(*) from storage_reservations;'
echo "-- signed_file_reservations"; q odc_org_org 'select count(*) from signed_file_reservations;'
echo "-- confirmed numbers"; q odc "select email from users where tax_number_confirmed_at is not null and email like '%@odc.local';"
echo "-- accounts"; q odc "select email, id, tax_number is not null, tax_number_confirmed_at is not null from users where email in ('b.vasylenko@odc.local','h.humeniuk@odc.local','a.semeniuk@odc.local','i.ivanenko@odc.local');"
echo "-- tmp web"; docker compose exec -T web sh -c 'ls -la /tmp | tail -20; ls /var/lib/odc; ls /var/lib/odc/storage 2>/dev/null; df -h /tmp | tail -1'
echo "-- tmp processing"; docker compose exec -T processing sh -c 'ls -laR /work /tmp | tail -30'
echo "-- worker tmp"; docker compose exec -T worker sh -c 'ls -la /tmp | tail'
docker compose exec -T web sh -c 'env | cut -d= -f1 | sort | grep -iE "documents|storage|antiv|processing|integr|limits|signing" '
free -m | head -3
