#!/usr/bin/env bash
# Read-only leftover check for the s3b stream.
cd /root/odc/deploy/stack || exit 1
q() { printf '%s' "$2" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d '"$1"' -At -f -'; }
echo "-- org docs s3b/pdf-s3b/eicar/annex (expect 0):"
q odc_org_org "select count(*) from documents where title ilike 's3b%' or title ilike 'pdf-s3b%' or title ilike 'eicar%' or title ilike 'annex%';"
echo "-- org templates s3b (expect 0):"
q odc_org_org "select count(*) from document_templates where name ilike 's3b%';"
echo "-- master unattached media today:"
q odc "select count(*) from media_files where news_article_id is null and created_at::date = current_date;"
echo "-- tickets s3b (expect 0):"
q odc "select count(*) from tickets where subject ilike 's3b%';"
