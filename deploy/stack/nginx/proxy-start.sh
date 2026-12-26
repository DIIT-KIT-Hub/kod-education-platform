#!/bin/sh
# Starts the stack's nginx with the rules of deploy/nginx/odc.conf — that very file, as the trial of deploy/container does,
# so the stack has every limit and header of production. Changed are the name, the addresses of the web process and of the
# authentication server, IPv6 (the stack's networks have none) and the access log: one JSON line per request with the code of a printed copy masked
# (log-format.conf). A sample these changes no longer fit stops the start instead of running with half of them.
set -eu

sample=/etc/odc/odc.conf.sample
format=/etc/odc/log-format.conf
target=/etc/nginx/conf.d/odc.conf
main=/run/odc-nginx.conf

case "${ODC_HOST:-}" in
    '' | .* | -* | *[!a-z0-9.-]*)
        echo "ODC_HOST must be a host name in lower case, without a port." >&2
        exit 2
        ;;
esac

# The snippet belongs to the logs; whatever it calls its format is used.
name="$(sed -n 's/^ *log_format  *\([A-Za-z0-9_]*\).*/\1/p' "$format")"
case "$name" in
    '' | odc | *[!A-Za-z0-9_]*)
        echo "nginx/log-format.conf must define exactly one log_format, not called odc." >&2
        exit 2
        ;;
esac

cp "$format" /etc/nginx/conf.d/00-log-format.conf
# Docker's own DNS server answers at 127.0.0.11: the address of a container may change when it is made again. The
# authentication server's upstream first: the rule after it takes every line that is left.
sed \
    -e "s/odc\.example\.gov\.ua/$ODC_HOST/g" \
    -e '/^upstream odc_auth {$/,/^}$/ s/^    server 127\.0\.0\.1:5000;$/    zone odc_auth_upstream 64k;\n    resolver 127.0.0.11 valid=10s ipv6=off;\n    server auth:8080 resolve;/' \
    -e 's/^    server 127\.0\.0\.1:5000;$/    zone odc_upstream 64k;\n    resolver 127.0.0.11 valid=10s ipv6=off;\n    server web:8080 resolve;/' \
    -e '/^ *listen \[::\]:/d' \
    -e "s#/var/log/nginx/odc\.access\.log odc;#/dev/stdout $name;#" \
    "$sample" > "$target"

grep -q "^    server_name $ODC_HOST;\$" "$target"
test "$(grep -c '^    server web:8080 resolve;$' "$target")" -eq 1
test "$(grep -c '^    server auth:8080 resolve;$' "$target")" -eq 1
grep -q '{ proxy_pass http://odc_auth; }$' "$target"
grep -q "^    access_log /dev/stdout $name;\$" "$target"
if grep -q -e '^ *server 127\.0\.0\.1:5000;' -e 'odc\.access\.log' "$target"; then
    echo "deploy/nginx/odc.conf changed: proxy-start.sh must follow it." >&2
    exit 2
fi

# The error log has no format: it writes the whole request line, the query and the code of a printed copy too. So it stays
# on this container's error stream only while nothing collects that stream; with compose.logs.yaml it goes to a file of a
# volume no other container mounts.
errors="${ODC_PROXY_ERROR_LOG:-/dev/stderr}"
sed "s#^error_log .*#error_log $errors notice;#" /etc/nginx/nginx.conf > "$main"
grep -q "^error_log $errors notice;\$" "$main"

if [ "$errors" != /dev/stderr ]; then
    # Two files of 50 MB at most.
    while sleep 600; do
        if [ "$(wc -c < "$errors")" -gt 52428800 ]; then
            mv "$errors" "$errors.1"
            kill -USR1 1
        fi
    done &
fi

nginx -t -c "$main"
exec nginx -c "$main" -g 'daemon off;'
