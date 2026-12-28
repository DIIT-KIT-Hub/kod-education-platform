#!/bin/bash
# How the keys are stored (lengths and shapes only) and what the trail says of their work.
D="$(dirname "$0")"
bash "$D/db.sh" odc <<'SQL'
\echo -- columns of api_keys
SELECT string_agg(column_name || ':' || data_type, ' ' ORDER BY ordinal_position) FROM information_schema.columns WHERE table_name = 'api_keys';
\echo -- entries of the platform about integrations
SELECT action, left(details, 90), left(user_agent, 60) FROM audit_entries WHERE action LIKE 'integrations.%' ORDER BY occurred_at DESC LIMIT 8;
SQL
bash "$D/db.sh" odc_org_org <<'SQL'
\echo -- organization trail: work of keys
SELECT action, left(details, 80), regexp_replace(left(user_agent, 100), '[0-9a-f]{8}-[0-9a-f-]+', '<id>') FROM audit_entries WHERE user_agent LIKE 'odc-api-key/%' ORDER BY occurred_at DESC LIMIT 12;
SQL
