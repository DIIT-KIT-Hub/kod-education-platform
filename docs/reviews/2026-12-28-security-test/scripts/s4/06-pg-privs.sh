#!/bin/bash
# S4 PostgreSQL privilege matrix via has_*_privilege (pure reads, no writes).
set +e
cd /root/odc/deploy/stack
run() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d "'"$2"'" -At -F "|" -f -' 2>&1; }

echo "===== MASTER (odc): odc_app table privileges on sensitive tables ====="
run "
with t(tbl) as (values
 ('audit_entries'),('audit_links'),('audit_checkpoints'),('audit_links_quarantine'),
 ('data_protection_keys'),('platform_secrets'),('tax_number_confirmations'),('trust_list_approvals'),
 ('users'),('user_tokens'),('refresh_token_families'),('organizations'),('memberships'),
 ('roles'),('role_permissions'),('outbox_messages'),('email_outbox'),('api_keys'),('__EFMigrationsHistory'),('logs'))
select tbl,
 has_table_privilege('odc_app','public.\"'||tbl||'\"','SELECT') s,
 has_table_privilege('odc_app','public.\"'||tbl||'\"','INSERT') i,
 has_table_privilege('odc_app','public.\"'||tbl||'\"','UPDATE') u,
 has_table_privilege('odc_app','public.\"'||tbl||'\"','DELETE') d,
 has_table_privilege('odc_app','public.\"'||tbl||'\"','TRUNCATE') t
from t order by tbl;" odc

echo; echo "===== MASTER: organizations column-level UPDATE grants for odc_app ====="
run "select column_name,
 has_column_privilege('odc_app','public.organizations',column_name,'UPDATE') upd
 from information_schema.columns where table_name='organizations' order by column_name;" odc

echo; echo "===== MASTER: schema/db privileges for odc_app ====="
run "select 'CREATE on schema public' k, has_schema_privilege('odc_app','public','CREATE') v
 union all select 'USAGE on schema public', has_schema_privilege('odc_app','public','USAGE')
 union all select 'CREATE on db odc', has_database_privilege('odc_app','odc','CREATE')
 union all select 'CONNECT on db odc', has_database_privilege('odc_app','odc','CONNECT')
 union all select 'CONNECT on odc_org_org', has_database_privilege('odc_app','odc_org_org','CONNECT')
 union all select 'CONNECT on odc_org_fund', has_database_privilege('odc_app','odc_org_fund','CONNECT');" odc

echo; echo "===== CROSS-TENANT: org app roles CONNECT to other dbs/master ====="
run "select 'org_org_app->odc' k, has_database_privilege('odc_org_org_app','odc','CONNECT') v
 union all select 'org_org_app->odc_org_fund', has_database_privilege('odc_org_org_app','odc_org_fund','CONNECT')
 union all select 'org_org_app->odc_org_nord', has_database_privilege('odc_org_org_app','odc_org_nord','CONNECT')
 union all select 'org_org_app->odc_org_org(own)', has_database_privilege('odc_org_org_app','odc_org_org','CONNECT')
 union all select 'org_fund_app->odc_org_org', has_database_privilege('odc_org_fund_app','odc_org_org','CONNECT')
 union all select 'odc_app->odc_org_org', has_database_privilege('odc_app','odc_org_org','CONNECT');" odc

echo; echo "===== ORG (odc_org_org): org_org_app privileges on audit + sensitive ====="
run "
with t(tbl) as (values ('audit_entries'),('audit_links'),('audit_checkpoints'),('documents'),('members'),('__EFMigrationsHistory'))
select tbl,
 has_table_privilege('odc_org_org_app','public.\"'||tbl||'\"','SELECT') s,
 has_table_privilege('odc_org_org_app','public.\"'||tbl||'\"','INSERT') i,
 has_table_privilege('odc_org_org_app','public.\"'||tbl||'\"','UPDATE') u,
 has_table_privilege('odc_org_org_app','public.\"'||tbl||'\"','DELETE') d
from t order by tbl;" odc_org_org
run "select 'CREATE on public' k, has_schema_privilege('odc_org_org_app','public','CREATE') v
 union all select 'CREATE on db', has_database_privilege('odc_org_org_app','odc_org_org','CREATE');" odc_org_org

echo; echo "===== PUBLIC pseudo-role grants on master db + schema ====="
run "select 'PUBLIC CONNECT odc' k, has_database_privilege('public','odc','CONNECT') v
 union all select 'PUBLIC CREATE public', has_schema_privilege('public','public','CREATE')
 union all select 'PUBLIC USAGE public', has_schema_privilege('public','public','USAGE')
 union all select 'PUBLIC TEMP odc', has_database_privilege('public','odc','TEMP');" odc

echo; echo "===== dangerous functions: EXECUTE for odc_app ====="
run "select p.proname, has_function_privilege('odc_app', p.oid, 'EXECUTE') ex
 from pg_proc p where p.proname in ('lo_import','lo_export','pg_read_file','pg_read_binary_file','pg_ls_dir','dblink','dblink_connect') order by 1;" odc
