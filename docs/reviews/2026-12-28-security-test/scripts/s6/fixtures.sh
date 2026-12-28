#!/bin/bash
# Real identifiers for the GET addresses (read-only SQL) into /root/pen-state/s6/ids.json, and the documents with the grounds of reading them into docs.json.
cd /root/odc/deploy/stack
q(){ { echo "set default_transaction_read_only = on;"; cat; } | docker compose exec -T db sh -c "PGPASSWORD=\"\$(cat /run/secrets/db_superuser_password)\" psql -U postgres -d $1 -At -q -f -"; }
q odc_org_org > /root/pen-state/s6/ids1.json <<'S'
select json_build_object(
'documents',(select id from documents where status='Approved' and package_id is null and annex_count>0 order by id limit 1),
'comment',(select id from document_comments limit 1),
'round',(select json_build_object('id',id,'doc',document_id) from acquaintance_rounds limit 1),
'entry',(select json_build_object('id',id,'round',round_id,'doc',document_id) from acquaintance_entries limit 1),
'appeals',(select id from appeals order by id limit 1),
'cases',(select id from case_files where document_count>0 order by id limit 1),
'contractdoc',(select document_id from contract_terms limit 1),
'counterparties',(select id from counterparties order by id limit 1),
'journals',(select id from registration_journals where not is_for_appeals limit 1),
'resolutions',(select id from resolutions limit 1),
'templates',(select id from document_templates limit 1),
'webhooks',(select id from webhook_subscriptions limit 1),
'units',(select id from organization_units order by id offset 3 limit 1),
'chat',(select json_build_object('id',a.id,'chat',a.chat_id) from chat_attachments a where thumbnail_key is not null limit 1),
'notifications',(select id from notifications limit 1),
'absent',(select member_id from member_absences limit 1));
S
q odc > /root/pen-state/s6/ids2.json <<'S'
select json_build_object(
'news',(select json_build_object('id',id,'slug',slug) from news_articles where published_at is not null limit 1),
'draft',(select json_build_object('id',id,'slug',slug) from news_articles where published_at is null limit 1),
'newscomment',(select json_build_object('id',id,'article',article_id) from news_comments where parent_id is null limit 1),
'ticket',(select json_build_object('id',a.id,'ticket',a.ticket_id) from ticket_attachments a limit 1),
'user',(select id from users where email='z.levchenko@odc.local'),
'role',(select id from roles where code='head'),
'unittype',(select id from unit_types limit 1),
'media',(select id from media_files limit 1));
S
q odc_org_org > /root/pen-state/s6/docs.json <<'S'
select json_agg(json_build_object('id',d.id,'status',d.status,'author',d.author_id,'unit',d.organization_unit_id,'package',d.package_id,'submitted',d.submitted_at,
 'route',(select coalesce(json_agg(json_build_object('u',s.user_id,'at',s.admitted_at)),'[]') from document_signers s where s.document_id=coalesce(d.package_id,d.id)),
 'acq',(select coalesce(json_agg(e.member_id),'[]') from acquaintance_entries e join acquaintance_rounds r on r.id=e.round_id where r.document_id=coalesce(d.package_id,d.id) and (r.state='Open' or e.state<>'Pending')),
 'res',(select coalesce(json_agg(distinct x.member),'[]') from (select ra.user_id member from resolution_assignees ra join resolutions r on r.id=ra.resolution_id where r.document_id=coalesce(d.package_id,d.id) union select r.author_id from resolutions r where r.document_id=coalesce(d.package_id,d.id)) x),
 'contract',(select c.responsible_id from contract_terms c where c.document_id=coalesce(d.package_id,d.id)))) from documents d;
S
q odc_org_org > /root/pen-state/s6/units.json <<'S'
select json_build_object('units',(select json_agg(json_build_object('id',id,'parent',parent_id,'code',code)) from organization_units),'positions',(select json_agg(json_build_object('u',user_id,'unit',organization_unit_id,'role',role_id)) from staff_positions));
S
wc -c /root/pen-state/s6/*.json; cat /root/pen-state/s6/ids1.json /root/pen-state/s6/ids2.json
