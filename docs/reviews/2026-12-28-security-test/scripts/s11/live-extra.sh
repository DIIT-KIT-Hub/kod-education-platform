#!/bin/bash
# Read-only: demo accounts in a Production cabinet (counts only), certificates' ends, masked compose settings, packages of the images.
cd /root/odc/deploy/stack || exit 1
q() { printf '%s' "$1" | docker compose exec -T db sh -c 'PGPASSWORD="$(cat /run/secrets/db_superuser_password)" psql -U postgres -d odc -At -f -'; }
echo "== environment"; docker compose exec -T web printenv ASPNETCORE_ENVIRONMENT
echo "== demo addresses: all | with password and active | of these without an authenticator"
q "BEGIN READ ONLY; SELECT count(*), count(*) FILTER (WHERE password_hash IS NOT NULL AND is_active), count(*) FILTER (WHERE password_hash IS NOT NULL AND is_active AND NOT two_factor_enabled) FROM users WHERE email LIKE '%@odc.local'; COMMIT;"
echo "== warnings of the start that name demo data"; docker compose logs web worker auth 2>/dev/null | grep -ciE 'demo|odc\.local'
echo "== certificates"; for c in /root/odc-state/tls/*.crt /root/odc-state/ca/*.crt; do echo "$(basename "$c") $(openssl x509 -in "$c" -noout -enddate -ext basicConstraints,extendedKeyUsage 2>/dev/null | tr -d '\n' | tr -s ' ')"; done
echo "== mail folder set"; docker compose exec -T worker sh -c '[ -n "$Email__PickupDirectory" ] && ls -ld "$Email__PickupDirectory"'
echo "== parser packages"
docker compose exec -T processing sh -c 'dpkg-query -W -f "\${Package} \${Version}\n" | grep -E "^(libreoffice-(core|writer)|poppler-utils|libpoppler|tesseract-ocr |liblept|libtiff|libpng|libjpeg|libopenjp|libwebp|libxml2|libfreetype|liblcms|zlib|libexpat|libharfbuzz|libssl|libc6|libarchive|libcurl|libnss3|curl|libgif)"'
echo "== web packages"; docker compose exec -T web sh -c 'dpkg-query -W -f "\${Package} \${Version}\n" | grep -E "^(libssl|openssl|libc6|libpq|zlib|perl-base|tar|libicu|postgresql-client|libkrb|libgssapi)"'
echo "== alpine"; docker compose exec -T proxy apk info -v 2>/dev/null | grep -E '^(libssl|libcrypto|musl|zlib|pcre2|libxml2|libexpat|curl|libcurl|tiff|libpng|busybox)'; docker compose exec -T valkey apk info -v 2>/dev/null | grep -E '^(libssl|libcrypto|musl|busybox)'
echo "== vips"; docker compose exec -T processing sh -c 'ls /app/runtimes/linux-x64/native 2>/dev/null'
