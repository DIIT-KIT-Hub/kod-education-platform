#!/bin/bash
# Reads (only reads) one real identifier per kind from each organization's database into /root/pen-state/s7/targets.json:
# objects none of this stream's accounts takes part in.
set -eu
cd /root/odc/deploy/stack
q(){ docker compose exec -T db sh -c "PGPASSWORD=\"\$(cat /run/secrets/db_superuser_password)\" psql -U postgres -d $1 -At -v ON_ERROR_STOP=1 -f -"; }
M="split_part(email,'@',1) in ('k.ponomarenko','k.savchenko','k.sydorenko','k.iakovenko','z.tarasenko','t.ivanenko','a.nesterenko','n.zakharchenko','d.hordiienko','h.stelmakh','a.romanenko','t.kovalchuk','k.zinchenko','i.pavlenko2','d.semeniuk','d.nazarenko')"
{
echo '{'
for o in org fund nord; do
[ $o = org ] || echo ','
echo "\"${o^^}\":"
q odc_org_$o <<SQL
with mine as (select id from members where $M),
hidden as (select d.* from documents d join organization_units u on u.id=d.organization_unit_id
  where d.package_id is null and u.code not in ('SEC','HR','TRAINING','COMM','ACC','DEV-WEB','KYIV-SALES','KYIV-SERVICE','FUND-VOL','FUND-FIN','NORD-SALES')
  and d.author_id not in (select id from mine)
  and not exists (select 1 from document_signers s where s.document_id=d.id and s.user_id in (select id from mine))
  and not exists (select 1 from acquaintance_entries s where s.document_id=d.id and s.member_id in (select id from mine))
  and not exists (select 1 from resolutions s left join resolution_assignees a on a.resolution_id=s.id where s.document_id=d.id and (s.author_id in (select id from mine) or a.user_id in (select id from mine)))
  and not exists (select 1 from contract_terms s where s.document_id=d.id and s.responsible_id in (select id from mine))
  and not exists (select 1 from appeal_files f join appeals a on a.id=f.appeal_id where f.document_id=d.id and a.executor_id in (select id from mine))),
chat as (select c.* from chats c where not exists (select 1 from chat_members m where m.chat_id=c.id and m.user_id in (select id from mine))),
app as (select a.* from appeals a where coalesce(a.executor_id not in (select id from mine),true) order by erased_at nulls first, id)
select json_strip_nulls(json_build_object(
'documents', (select json_object_agg(status,id) from (select distinct on (status) status,id from hidden order by status,id) x),
'titles', (select json_object_agg(id,title) from (select distinct on (status) status,id,title from hidden order by status,id) x),
'comment', (select json_build_object('id',c.document_id,'commentId',c.id) from document_comments c join hidden h on h.id=c.document_id where c.deleted_at is null limit 1),
'annex', (select json_build_object('id',d.package_id,'annexId',d.id) from documents d join hidden h on h.id=d.package_id limit 1),
'link', (select json_build_object('id',l.from_id,'linkId',l.id) from document_links l join hidden h on h.id=l.from_id limit 1),
'contract', (select h.id from contract_terms c join hidden h on h.id=c.document_id limit 1),
'registered', (select h.id from document_registrations c join hidden h on h.id=c.document_id limit 1),
'filed', (select h.id from hidden h where case_file_id is not null limit 1),
'round', coalesce((select json_build_object('id',r.document_id,'roundId',r.id,'entryId',e.id) from acquaintance_rounds r join acquaintance_entries e on e.round_id=r.id join hidden h on h.id=r.document_id limit 1),(select json_build_object('id',r.document_id,'roundId',r.id,'entryId',e.id) from acquaintance_rounds r join acquaintance_entries e on e.round_id=r.id limit 1)),
'resolution', (select json_build_object('id',r.id,'userId',a.user_id,'documentId',r.document_id) from resolutions r join resolution_assignees a on a.resolution_id=r.id join hidden h on h.id=r.document_id order by (r.state='Cancelled'),r.id limit 1),
'type', (select id from document_types where not is_built_in order by code limit 1),
'template', (select id from document_templates order by id limit 1),
'letterhead', (select id from letterheads order by id limit 1),
'personalRoute', (select id from saved_routes where not is_shared and owner_id not in (select id from mine) order by id limit 1),
'sharedRoute', (select id from saved_routes where is_shared order by id limit 1),
'group', (select id from signer_groups order by id limit 1),
'absence', (select json_build_object('memberId',member_id,'id',id) from member_absences where member_id not in (select id from mine) and substitute_id not in (select id from mine) limit 1),
'journal', (select id from registration_journals where not is_built_in order by code limit 1),
'counterparty', (select id from counterparties order by id limit 1),
'caseFile', (select id from case_files where document_count>0 order by id limit 1),
'heldCase', (select id from legal_holds where lifted_at is null limit 1),
'act', (select id from destruction_acts limit 1),
'appeal', (select id from app limit 1),
'appealFile', (select json_build_object('id',f.appeal_id,'documentId',f.document_id) from appeal_files f join app on app.id=f.appeal_id limit 1),
'topic', (select id from appeal_topics where is_active order by id limit 1),
'day', (select id from non_working_days order by id limit 1),
'chat', (select json_build_object('id',m.chat_id,'messageId',m.id,'userId',m.author_id) from chat_messages m join chat on chat.id=m.chat_id where not m.is_deleted and m.kind='Text' limit 1),
'attachment', (select json_build_object('id',a.chat_id,'attachmentId',a.id) from chat_attachments a join chat on chat.id=a.chat_id limit 1),
'photo', (select json_build_object('id',a.chat_id,'attachmentId',a.id) from chat_attachments a join chat on chat.id=a.chat_id where a.thumbnail_key is not null limit 1),
'unit', (select id from organization_units where parent_id is not null and code in ('LEGAL','FUND-BOARD','NORD-LEGAL') limit 1),
'root', (select id from organization_units where parent_id is null),
'unitType', (select type_id from organization_units where parent_id is not null limit 1),
'user', (select m.id from members m join staff_positions s on s.user_id=m.id join organization_units u on u.id=s.organization_unit_id where m.id not in (select id from mine) and m.is_active and not m.awaits_activation and u.code in ('LEGAL','FUND-BOARD','NORD-LEGAL') order by m.id limit 1),
'userEmail', (select m.email::text from members m join staff_positions s on s.user_id=m.id join organization_units u on u.id=s.organization_unit_id where m.id not in (select id from mine) and m.is_active and not m.awaits_activation and u.code in ('LEGAL','FUND-BOARD','NORD-LEGAL') order by m.id limit 1),
'notification', (select id from notifications where user_id not in (select id from mine) order by id limit 1),
'webhook', (select id from webhook_subscriptions limit 1),
'delivery', (select id from webhook_deliveries limit 1),
'mine', (select json_object_agg(split_part(email,'@',1),id) from members where $M)
));
SQL
done
echo ',"master":'
q odc <<SQL
with mine as (select id from users where $M)
select json_strip_nulls(json_build_object(
'ticket', (select json_build_object('id',t.id,'before',m.id) from tickets t join ticket_messages m on m.ticket_id=t.id where t.author_id not in (select id from mine) limit 1),
'ticketFile', (select json_build_object('id',a.ticket_id,'attachmentId',a.id) from ticket_attachments a join tickets t on t.id=a.ticket_id where t.author_id not in (select id from mine) order by (a.thumbnail_key is null) limit 1),
'role', (select id from roles where code='head'),
'apiKey', (select id from api_keys where user_id not in (select id from mine) limit 1),
'scim', (select json_build_object('id',c.id,'org',o.code) from scim_connections c join organizations o on o.id=c.organization_id limit 1),
'newsDraft', (select json_build_object('id',id,'slug',slug) from news_articles where published_at is null limit 1),
'session', (select id from refresh_token_families where user_id not in (select id from mine) limit 1),
'news', (select json_build_object('id',id,'slug',slug) from news_articles where published_at is not null limit 1),
'draftImage', (select m.id from media_files m join news_articles a on a.id=m.news_article_id where a.published_at is null and m.owner_id not in (select id from mine) limit 1),
'looseImage', (select id from media_files where purpose='News' and news_article_id is null and owner_id not in (select id from mine) limit 1),
'purposes', (select json_object_agg(purpose,c) from (select purpose,count(*) c from media_files group by 1) x)
));
SQL
echo '}'
} > /root/pen-state/s7/targets.json
chmod 600 /root/pen-state/s7/targets.json
python3 - <<'P'
import json
d=json.load(open('/root/pen-state/s7/targets.json'))
for o in d: print(o, {k:(v if k!='titles' and k!='userEmail' and k!='mine' else '…') for k,v in d[o].items()})
P
