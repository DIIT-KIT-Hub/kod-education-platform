#!/bin/bash
# Read-only: the state of the stream's accounts, their newest guards and audit entries. usage: state.sh [entries] [address-part]
cd /root/odc/deploy/stack
q(){ printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc -At -f -'; }
date -u
q "select email,'active='||is_active,'pw='||(password_hash is not null),'2fa='||two_factor_enabled,'fail='||access_failed_count,'lock='||coalesce(lockout_end::text,'-'),'notice='||coalesce(lockout_notice_sent_at::text,'-'),'reset='||coalesce(authenticator_reset_at::text,'-'),'passkeys='||(select count(*) from passkeys p where p.user_id=u.id),'families='||(select count(*) from refresh_token_families f where f.user_id=u.id and f.expires_at>now()) from users u where split_part(email,'@',1) in ('b.kuzmenko','a.kushnir','a.mishchenko','a.radchenko','b.iakovenko','i.hrytsenko','i.humeniuk','p.marchenko') order by 1"
echo "== audit"
q "select a.occurred_at,split_part(u.email,'@',1),a.action,left(a.details,170) from audit_entries a left join users u on u.id::text=a.user_id::text where u.email like '%${2:-}%' and split_part(u.email,'@',1) in ('b.kuzmenko','a.kushnir','a.mishchenko','a.radchenko','b.iakovenko','i.hrytsenko','i.humeniuk','p.marchenko') order by a.occurred_at desc limit ${1:-25}"
echo "== guards"
q "select left(key,8),failures,window_ends_at,locked_until from sign_in_guards order by window_ends_at desc limit 15"
