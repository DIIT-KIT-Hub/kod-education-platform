#!/bin/bash
# S4: "attacker with SQL as the application role" — each attempt in BEGIN...ROLLBACK, nothing persisted.
# Run as superuser but SET ROLE to the app/owner role so grants+triggers apply to that identity.
set +e
cd /root/odc/deploy/stack
psqlm() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d "'"$2"'" -v ON_ERROR_STOP=0 -f -' 2>&1; }

echo "################## MASTER db, identity = odc_app ##################"
psqlm "
\\echo '== A1: CREATE TABLE (expect: permission denied) =='
begin; set role odc_app; create table s4_evil(x int); rollback;
\\echo '== A2: CREATE FUNCTION in public (expect: permission denied for schema public) =='
begin; set role odc_app; create function s4_f() returns int language sql as 'select 1'; rollback;
\\echo '== A3: UPDATE audit_entries (expect: permission denied, no UPDATE grant) =='
begin; set role odc_app; update audit_entries set details='x' where true; rollback;
\\echo '== A4: DELETE audit_entries (expect: permission denied) =='
begin; set role odc_app; delete from audit_entries where true; rollback;
\\echo '== A5: UPDATE organizations SET owner_password (expect: denied, column not granted) =='
begin; set role odc_app; update organizations set owner_password='x'; rollback;
\\echo '== A6: UPDATE organizations SET deletion_ticket (expect: denied) =='
begin; set role odc_app; update organizations set deletion_ticket='x'; rollback;
\\echo '== A7: UPDATE organizations SET state (expect: ALLOWED - count rows, rolled back) =='
begin; set role odc_app; update organizations set state=state; select 'updated '||count(*) from organizations; rollback;
\\echo '== A8: INSERT forged audit_entries + audit_links (expect: ALLOWED by grant; tamper caught only at app verify) =='
begin; set role odc_app;
  insert into audit_entries(id, occurred_at, action, category, details, trail)
    values (gen_random_uuid(), now(), 's4.test.marker', 'test', 'S4-ROLLED-BACK', 'platform');
  select 'insert audit_entries ok';
rollback;
\\echo '== A9: UPDATE data_protection_keys (expect: denied) =='
begin; set role odc_app; update data_protection_keys set data='x'; rollback;
\\echo '== A10: UPDATE users set password hash (expect: ALLOWED by grant) =='
begin; set role odc_app; update users set concurrency_stamp=concurrency_stamp where false; select 'users update grant ok (0 rows)'; rollback;
\\echo '== A11: read secret columns (SELECT allowed) - show lengths only =='
begin; set role odc_app;
  select 'users.password_hash len' , length(password_hash) from users where password_hash is not null limit 1;
  select 'user_tokens rows', count(*) from user_tokens;
  select 'data_protection_keys rows', count(*) from data_protection_keys;
  select 'platform_secrets rows + data len', count(*), max(length(data::text)) from platform_secrets;
rollback;
\\echo '== A12: api_keys INSERT (mint a key) grant check (ALLOWED) =='
begin; set role odc_app; select has_table_privilege('odc_app','api_keys','INSERT') as can_insert_api_keys; rollback;
\\echo '== A13: outbox_messages / email_outbox write grants =='
begin; set role odc_app; select has_table_privilege('odc_app','outbox_messages','INSERT') outbox_ins, has_table_privilege('odc_app','email_outbox','INSERT') email_ins; rollback;
\\echo '== A14: TRUNCATE audit_entries (expect denied) =='
begin; set role odc_app; truncate audit_entries; rollback;
" odc

echo; echo "################## MASTER db, identity = odc (master owner) ##################"
psqlm "
\\echo '== B1: owner DELETE audit_entries (expect: trigger blocks - append only) =='
begin; set role odc; delete from audit_entries where true; rollback;
\\echo '== B2: owner UPDATE audit_entries (expect: trigger blocks) =='
begin; set role odc; update audit_entries set details='x' where true; rollback;
\\echo '== B3: owner TRUNCATE audit_entries (expect: trigger/none) =='
begin; set role odc; truncate audit_entries; rollback;
\\echo '== B4: owner DELETE audit_links (expect: trigger blocks) =='
begin; set role odc; delete from audit_links where true; rollback;
" odc

echo; echo "################## ORG db odc_org_org, identity = odc_org_org_app ##################"
psqlm "
\\echo '== C1: app UPDATE audit_entries (expect denied) =='
begin; set role odc_org_org_app; update audit_entries set details='x' where true; rollback;
\\echo '== C2: app DELETE audit_entries (expect denied) =='
begin; set role odc_org_org_app; delete from audit_entries where true; rollback;
\\echo '== C3: app CREATE TABLE (expect denied) =='
begin; set role odc_org_org_app; create table s4_evil(x int); rollback;
" odc_org_org

echo; echo "################## ORG db odc_org_org, identity = owner ##################"
psqlm "
\\echo '== D1: owner DELETE audit_entries (expect: trigger blocks) =='
begin; set role odc_org_org_owner; delete from audit_entries where true; rollback;
\\echo '== D2: owner UPDATE audit_links (expect: trigger blocks) =='
begin; set role odc_org_org_owner; update audit_links set hash=hash where true; rollback;
" odc_org_org
