#!/bin/bash
# S4: full per-table write surface for the application roles.
set +e
cd /root/odc/deploy/stack
run() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d "'"$2"'" -At -F "|" -f -' 2>&1; }

echo "===== MASTER: tables where odc_app has INSERT/UPDATE/DELETE/TRUNCATE (shows write surface) ====="
run "
select c.relname,
  case when has_table_privilege('odc_app', c.oid,'SELECT') then 'S' else '-' end||
  case when has_table_privilege('odc_app', c.oid,'INSERT') then 'I' else '-' end||
  case when has_table_privilege('odc_app', c.oid,'UPDATE') then 'U' else '-' end||
  case when has_table_privilege('odc_app', c.oid,'DELETE') then 'D' else '-' end||
  case when has_table_privilege('odc_app', c.oid,'TRUNCATE') then 'T' else '-' end as priv
from pg_class c join pg_namespace n on n.oid=c.relnamespace
where n.nspname='public' and c.relkind='r'
order by c.relname;" odc

echo; echo "===== MASTER: all table names (for reference) ====="
run "select string_agg(relname,', ' order by relname) from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname='public' and c.relkind='r';" odc

echo; echo "===== sequences: can odc_app USAGE/UPDATE them? (sample) ====="
run "select c.relname, has_sequence_privilege('odc_app',c.oid,'USAGE') usg, has_sequence_privilege('odc_app',c.oid,'UPDATE') upd
 from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname='public' and c.relkind='S' order by 1 limit 10;" odc
