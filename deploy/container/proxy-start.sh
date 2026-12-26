#!/bin/sh
# Starts the trial's nginx with the rules of deploy/nginx/odc.conf — that very file, so the trial has every limit and
# header of production. Only what a container has otherwise is changed: the name, the address of the cabinet, IPv6 (the
# trial's network has none) and the access log (to the container's output). A sample these changes no longer fit stops the
# start instead of running with half of them.
set -eu

sample=/etc/odc/odc.conf.sample
target=/etc/nginx/conf.d/odc.conf

case "${ODC_HOST:-}" in
    '' | .* | -* | *[!a-z0-9.-]*)
        echo "ODC_HOST must be a host name in lower case, without a port." >&2
        exit 2
        ;;
esac

# Docker's own DNS server answers at 127.0.0.11: the cabinet's address changes when its container is made again. The trial
# is one process, so both upstreams lead to it; each needs a zone of its own name, hence the rule for odc_auth first.
sed \
    -e "s/odc\.example\.gov\.ua/$ODC_HOST/g" \
    -e '/^upstream odc_auth {$/,/^}$/ s/^    server 127\.0\.0\.1:5000;$/    zone odc_auth_upstream 64k;\n    resolver 127.0.0.11 valid=10s ipv6=off;\n    server odc:8080 resolve;/' \
    -e 's/^    server 127\.0\.0\.1:5000;$/    zone odc_upstream 64k;\n    resolver 127.0.0.11 valid=10s ipv6=off;\n    server odc:8080 resolve;/' \
    -e '/^ *listen \[::\]:/d' \
    -e 's#/var/log/nginx/odc\.access\.log#/var/log/nginx/access.log#' \
    "$sample" > "$target"

grep -q "^    server_name $ODC_HOST;\$" "$target"
test "$(grep -c '^    server odc:8080 resolve;$' "$target")" -eq 2
test "$(grep -c '^    zone odc_auth_upstream 64k;$' "$target")" -eq 1
grep -q '{ proxy_pass http://odc_auth; }$' "$target"
grep -q '^    access_log /var/log/nginx/access\.log odc;$' "$target"
if grep -q '^ *server 127\.0\.0\.1:5000;' "$target"; then
    echo "deploy/nginx/odc.conf changed: proxy-start.sh must follow it." >&2
    exit 2
fi

nginx -t
exec nginx -g 'daemon off;'
