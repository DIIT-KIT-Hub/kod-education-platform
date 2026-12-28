#!/bin/bash
set +e
cd /root/odc/deploy/stack
run() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d "'"$2"'" -v ON_ERROR_STOP=0 -f -' 2>&1; }

echo "== columns of audit_entries / platform_secrets / data_protection_keys =="
run "select 'audit_entries', string_agg(column_name,',' order by ordinal_position) from information_schema.columns where table_name='audit_entries';" odc
run "select 'platform_secrets', string_agg(column_name,',') from information_schema.columns where table_name='platform_secrets';" odc
run "select 'data_protection_keys', string_agg(column_name,',') from information_schema.columns where table_name='data_protection_keys';" odc

echo; echo "== A14 re-test: app TRUNCATE audit_entries (expect permission denied) =="
run "begin; set role odc_app; truncate table audit_entries; rollback;" odc

echo; echo "== app INSERT forged audit_entry with real columns (rolled back; marker S4-ROLLED-BACK) =="
run "begin; set role odc_app; insert into audit_entries(id,action,details,trail,occurred_at) select gen_random_uuid(),'s4.marker','S4-ROLLED-BACK',trail,now() from audit_entries limit 1; select 'rows after insert (in txn)', count(*) filter (where details='S4-ROLLED-BACK') from audit_entries; rollback;" odc

echo; echo "== platform_secrets: is the value a DP-encrypted blob? show name + value length only =="
run "begin; set role odc_app; select name, length(value::text) as val_len, left(value::text,24) as head from platform_secrets order by name; rollback;" odc

echo; echo "== outbox_messages: is payload encrypted? show one masked sample (length + first bytes) =="
run "begin; set role odc_app; select octet_length(payload) plen, left(encode(convert_to(left(payload::text,40),'UTF8'),'escape'),40) head from outbox_messages limit 1; rollback;" odc
run "select 'outbox cols', string_agg(column_name,',' order by ordinal_position) from information_schema.columns where table_name='outbox_messages';" odc

echo; echo "== email_outbox: is body DP-encrypted? columns + masked length of the payload-ish column =="
run "select 'email_outbox cols', string_agg(column_name,',' order by ordinal_position) from information_schema.columns where table_name='email_outbox';" odc
