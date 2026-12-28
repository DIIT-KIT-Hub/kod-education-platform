set +e
cd /root/odc/deploy/stack
run() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc -At -F "|" -f -' 2>&1; }
echo "== email_outbox.payload head (DP?) =="
run "select left(payload::text,16) from email_outbox limit 1;"
echo "count:"; run "select count(*) from email_outbox;"
echo "== data_protection_keys.xml head (encrypted-to-cert?) =="
run "select left(xml,80) from data_protection_keys limit 1;"
echo "== outbox_messages sample type (plaintext) + count =="
run "select type from outbox_messages limit 3;"
run "select count(*) from outbox_messages;"
