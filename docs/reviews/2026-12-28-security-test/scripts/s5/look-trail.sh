#!/bin/bash
# What the stream's work left in the audit trails and the log: counts, never the values. Read-only.
here=$(dirname "$0")
for db in odc odc_org_org odc_org_fund; do
    echo "== $db"
    bash "$here/db.sh" $db <<'S'
SELECT action, left(user_agent, 90) FROM audit_entries WHERE user_agent LIKE '%s5-spoof%' LIMIT 3;
SELECT 'entries with a full token', count(*) FROM audit_entries e WHERE row_to_json(e)::text ~ 'odc_(pat|scim)_[0-9a-f]{32}_[A-Za-z0-9_-]{43}|odc_whsec_[A-Za-z0-9_-]{43}';
SELECT action, count(*) FROM audit_entries WHERE action LIKE 'integrations.%' AND occurred_at > now() - interval '4 hours' GROUP BY 1 ORDER BY 1;
S
done
bash "$here/db.sh" odc <<'S'
SELECT 'provider secret in the trail', substring(changes::text from '"ClientSecret[^,}]*') FROM audit_entries WHERE action LIKE 'auth.%provider%' AND changes::text LIKE '%Secret%' LIMIT 2;
SELECT 'actions of providers', action, count(*) FROM audit_entries WHERE action LIKE '%provider%' GROUP BY 1, 2;
S
bash "$here/db.sh" odc_org_org <<'S'
SELECT 'webhook in the trail', substring(changes::text from '"Secret"[^,}]*') FROM audit_entries WHERE action LIKE 'integrations.webhook%' AND changes::text LIKE '%Secret%' LIMIT 2;
SELECT event_type, payload::text FROM webhook_deliveries d JOIN webhook_subscriptions s ON s.id = d.subscription_id WHERE s.name = 's5 sink' AND event_type IN ('document.approved', 'document.refused', 'ping') ORDER BY d.created_at DESC LIMIT 3;
SELECT 'titles in payloads', count(*) FROM webhook_deliveries WHERE payload::text ~* 'Унікальназва|S5SECRET|s5 відмова|причина';
SELECT 'schedule', attempts, count(*), round(avg(extract(epoch FROM next_attempt_at - last_attempt_at) / 60)::numeric, 1) FROM webhook_deliveries d JOIN webhook_subscriptions s ON s.id = d.subscription_id WHERE s.name = 's5 sink' AND attempts > 0 AND status = 'Pending' GROUP BY attempts ORDER BY attempts;
S
echo "== containers' output with a full token or an unsubscribe token (lines)"
for c in web worker auth proxy; do
    printf '%s %s\n' "$c" "$(docker logs odc-stack-$c-1 2>&1 | grep -cE 'odc_(pat|scim)_[0-9a-f]{32}_[A-Za-z0-9_-]{20}|odc_whsec_[A-Za-z0-9_-]{20}|token=CfDJ8|access_token=')"
done
