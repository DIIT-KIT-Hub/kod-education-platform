#!/bin/bash
# The last notifications about documents, the e-mail planned for each, and the person's own choice.
. /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/lib.sh
q odc_org_org "select left(m.email,3), n.kind, n.created_at, n.read_at is not null as read, d.state from notifications n join members m on m.id=n.user_id left join notification_deliveries d on d.notification_id=n.id where n.kind like 'DocumentTo%' order by n.created_at desc limit 4"
q odc "select left(u.email,3), u.email_confirmed, p.category, p.email from users u left join notification_preferences p on p.user_id=u.id where u.email in ('s.tkachuk@odc.local','t.petrenko@odc.local') order by 1,3"
q odc "select count(distinct user_id) from notification_preferences where email='Off'"; q odc "select count(*) from users where password_hash is not null"
