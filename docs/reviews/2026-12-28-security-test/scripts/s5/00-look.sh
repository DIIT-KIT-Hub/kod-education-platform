#!/bin/bash
# What the stream starts from: rights of its accounts, integrations that exist already, settings of the channels (set or not).
D="$(dirname "$0")"
bash "$D/db.sh" odc <<'SQL'
\echo -- organizations
SELECT code, state, database_name FROM organizations ORDER BY code;
\echo -- counts
SELECT 'api_keys', count(*) FROM api_keys UNION ALL SELECT 'scim_connections', count(*) FROM scim_connections UNION ALL SELECT 'provisioned_accounts', count(*) FROM provisioned_accounts UNION ALL SELECT 'identity_providers', count(*) FROM identity_providers UNION ALL SELECT 'push_subscriptions', count(*) FROM push_subscriptions UNION ALL SELECT 'telegram_links', count(*) FROM telegram_links;
\echo -- memberships of my accounts
SELECT u.email, o.code, u.is_active, u.email_confirmed FROM users u LEFT JOIN memberships m ON m.user_id = u.id LEFT JOIN organizations o ON o.id = m.organization_id WHERE u.email IN ('engineer@odc.local','l.lytvyn@odc.local','m.ponomarenko@odc.local','m.romaniuk@odc.local','n.stelmakh@odc.local','k.kostiuk@odc.local','m.savchenko@odc.local','n.petrenko@odc.local') ORDER BY 2, 1;
\echo -- roles
SELECT r.code, r.name, count(p.id) FROM roles r LEFT JOIN role_permissions p ON p.role_id = r.id GROUP BY 1, 2 ORDER BY 1;
SQL
for c in org fund nord; do
echo "== $c"
bash "$D/db.sh" "odc_org_$c" <<'SQL'
SELECT m.email, s.role_id, ou.name FROM members m JOIN staff_positions s ON s.user_id = m.id JOIN organization_units ou ON ou.id = s.organization_unit_id WHERE m.email IN ('engineer@odc.local','l.lytvyn@odc.local','m.ponomarenko@odc.local','m.romaniuk@odc.local','n.stelmakh@odc.local','k.kostiuk@odc.local','m.savchenko@odc.local','n.petrenko@odc.local') ORDER BY 1;
SELECT m.email, o.claim_type, o.claim_value FROM permission_overrides o JOIN members m ON m.id = o.user_id;
SELECT 'webhooks', count(*) FROM webhook_subscriptions;
SQL
done
cd /root/odc/deploy/stack
for s in web auth worker; do echo "== settings of $s (names only)"; docker compose exec -T $s sh -c 'env | cut -d= -f1 | grep -E "Notifications|Integrations|Email|OTEL|Ldap|RateLimits|Search|Storage" ; ls /run/secrets' | sort | tr '\n' ' '; echo; done
