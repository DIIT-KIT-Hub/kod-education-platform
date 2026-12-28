#!/bin/bash
# S4 PostgreSQL read-only enumeration (superuser, inspection only).
set +e
cd /root/odc/deploy/stack
run() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d "'"$2"'" -At -F "|" -f -' 2>&1; }

echo "===== roles (pg_roles) ====="
run "select rolname,rolsuper,rolcreaterole,rolcreatedb,rolcanlogin,rolreplication,rolbypassrls,rolconnlimit from pg_roles order by rolname;" postgres

echo; echo "===== role memberships (who is member of what) ====="
run "select r.rolname as member, g.rolname as granted, m.admin_option from pg_auth_members m join pg_roles r on r.oid=m.member join pg_roles g on g.oid=m.roleid order by 1,2;" postgres

echo; echo "===== rolconfig (per-role settings: search_path, timeouts) ====="
run "select rolname, rolconfig from pg_roles where rolconfig is not null order by rolname;" postgres

echo; echo "===== databases + owners ====="
run "select datname, pg_catalog.pg_get_userbyid(datdba) as owner, datconnlimit from pg_database where datname like 'odc%' order by datname;" postgres

echo; echo "===== key server settings ====="
run "select name,setting from pg_settings where name in ('ssl','password_encryption','listen_addresses','shared_preload_libraries','log_statement','log_connections','log_disconnections','log_min_duration_statement','log_line_prefix','statement_timeout','idle_in_transaction_session_timeout','idle_session_timeout','row_security','fsync','full_page_writes','autovacuum','track_counts','max_connections','unix_socket_permissions','unix_socket_directories') order by name;" postgres

echo; echo "===== installed extensions (master) ====="
run "select extname,extversion from pg_extension order by 1;" odc
echo "--- extensions in odc_org_org ---"
run "select extname,extversion from pg_extension order by 1;" odc_org_org

echo; echo "===== pg_hba.conf ====="
docker compose exec -T db sh -c 'cat "$PGDATA/pg_hba.conf" 2>/dev/null || cat /var/lib/postgresql/data/pg_hba.conf 2>/dev/null || cat /var/lib/postgresql/*/data/pg_hba.conf 2>/dev/null' 2>&1 | grep -vE '^\s*#|^\s*$'

echo; echo "===== socket perms + listen ====="
docker compose exec -T db sh -c 'ls -la /run/postgresql/' 2>&1
run "show unix_socket_permissions;" postgres
