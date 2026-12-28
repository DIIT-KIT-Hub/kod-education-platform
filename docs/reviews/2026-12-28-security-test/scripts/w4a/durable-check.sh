#!/bin/bash
# Compares what durable.mjs was told with what the database and the storage hold. usage: durable-check.sh OUT
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
J=/root/pen-state/w4a/out/$1; T=/root/pen-state/w4a/out/check.sql
python3 - "$J" > $T <<'PY'
import json,sys
l=json.load(open(sys.argv[1])); L=lambda x: "array["+",".join("'%s'"%i for i in x)+"]::text[]"
U=[x[0] for x in l['docsUnknown']]; A=[x[0] for x in l['acksUnknown']]
print(f"select 'acknowledged documents {len(l['docs'])}, missing', count(*) from unnest({L(l['docs'])}) t where not exists (select 1 from documents d where d.title=t);")
print(f"select 'documents without a clear answer {len(U)}, of them saved', count(*) from documents where title = any({L(U)});")
print(f"select 'titles saved twice', count(*) from (select title from documents where title like 'W4A durable %' group by 1 having count(*)>1) x;")
print(f"select 'decisions acknowledged {len(l['acks'])}, not finished', count(*) from documents where id::text = any({L(l['acks'])}) and status <> 'Approved';")
print(f"select 'decisions without a clear answer {len(A)}, status '||status, count(*) from documents where id::text = any({L(A)}) group by status;")
print(f"select 'messages acknowledged {len(l['msgs'])}, missing', count(*) from unnest({L(l['msgs'])}) t where not exists (select 1 from chat_messages m where m.client_id::text=t);")
print("select 'sequence gaps', count(*) from (select sequence - lag(sequence) over (order by sequence) g from chat_messages where chat_id='%s') x where g<>1;"%l['chat'])
print("select 'documents of the run without participants', count(*) from documents d where title like 'W4A durable %' and not exists (select 1 from document_signers s where s.document_id=d.id);")
print("select 'outbox waiting', count(*) from outbox_messages where processed_at is null and dead_at is null union all select 'outbox dead', count(*) from outbox_messages where dead_at is not null union all select 'reservations', count(*) from storage_reservations;")
PY
q odc_org_org "$(cat $T)"; rm -f $T
q odc_org_org "select column_name from information_schema.columns where table_name='documents' and (column_name like '%key%' or column_name like '%file%')" | tr '\n' ' '; echo
