#!/bin/sh
# Starts the stack's nginx with the rules of deploy/nginx/odc.conf — that very file, as the trial of deploy/container does,
# so the stack has every limit and header of production. Changed are the name, the addresses of the web process and of the
# authentication server (ODC_WEB_ADDRESS, ODC_AUTH_ADDRESS: theirs in the proxy's network), IPv6 (the stack's networks have
# none) and the access log: one JSON line per request with the code of a printed copy masked (log-format.conf). A sample
# these changes no longer fit stops the start instead of running with half of them.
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

# Whether a value is an IPv4 address: four numbers of 0 to 255 without a leading zero, and nothing else.
ipv4() {
    case "$1" in
        '' | *[!0-9.]* | .* | *. | *..* | *.*.*.*.* | *[0-9][0-9][0-9][0-9]*) return 1 ;;
        *.*.*.*) ;;
        *) return 1 ;;
    esac
    rest="$1"
    while [ -n "$rest" ]; do
        part="${rest%%.*}"
        case "$part" in
            0?*) return 1 ;;
        esac
        [ "$part" -le 255 ] || return 1
        case "$rest" in
            *.*) rest="${rest#*.}" ;;
            *) rest='' ;;
        esac
    done
}

# The processes are named by their addresses in the proxy's network and never by a name. A name is asked of Docker's DNS
# server (127.0.0.11), which passes one it does not know yet to the resolver of the machine: right after a restart of
# Docker the proxy was up before "auth" was registered, the name was answered with an address of the internet, and
# requests with their cookies went there in plain HTTP until the name was asked again (found live, 2026-12-26).
for address in "${ODC_WEB_ADDRESS:-}" "${ODC_AUTH_ADDRESS:-}"; do
    if ! ipv4 "$address"; then
        echo "ODC_WEB_ADDRESS and ODC_AUTH_ADDRESS must be IPv4 addresses, never names." >&2
        exit 2
    fi
done
if [ "$ODC_WEB_ADDRESS" = "$ODC_AUTH_ADDRESS" ]; then
    echo "ODC_WEB_ADDRESS and ODC_AUTH_ADDRESS must be two addresses." >&2
    exit 2
fi

# The snippet belongs to the logs; whatever it calls its format is used.
name="$(sed -n 's/^ *log_format  *\([A-Za-z0-9_]*\).*/\1/p' "$format")"
case "$name" in
    '' | odc | *[!A-Za-z0-9_]*)
        echo "nginx/log-format.conf must define exactly one log_format, not called odc." >&2
        exit 2
        ;;
esac

cp "$format" /etc/nginx/conf.d/00-log-format.conf
# The authentication server's upstream first: the rule after it takes every line that is left.
sed \
    -e "s/odc\.example\.gov\.ua/$ODC_HOST/g" \
    -e "/^upstream odc_auth {\$/,/^}\$/ s/^    server 127\.0\.0\.1:5000;\$/    server $ODC_AUTH_ADDRESS:8080;/" \
    -e "s/^    server 127\.0\.0\.1:5000;\$/    server $ODC_WEB_ADDRESS:8080;/" \
    -e '/^ *listen \[::\]:/d' \
    -e "s#/var/log/nginx/odc\.access\.log odc;#/dev/stdout $name;#" \
    "$sample" > "$target"

grep -q "^    server_name $ODC_HOST;\$" "$target"
test "$(grep -cxF "    server $ODC_WEB_ADDRESS:8080;" "$target")" -eq 1
test "$(grep -cxF "    server $ODC_AUTH_ADDRESS:8080;" "$target")" -eq 1
grep -q '{ proxy_pass http://odc_auth; }$' "$target"
grep -q "^    access_log /dev/stdout $name;\$" "$target"
if grep -q -e '^ *server 127\.0\.0\.1:5000;' -e 'odc\.access\.log' "$target"; then
    echo "deploy/nginx/odc.conf changed: proxy-start.sh must follow it." >&2
    exit 2
fi
# Nothing of the configuration asks a name server: no resolver, and every server of an upstream is an address.
if grep -q -e '^ *resolver ' -e ' resolve;' "$target" \
    || grep -E '^ +server [^ ;]+;' "$target" | grep -q -v -E '^ +server ([0-9]{1,3}\.){3}[0-9]{1,3}:[0-9]+;$'; then
    echo "The proxy's configuration names a server by a name: deploy/nginx/odc.conf changed, proxy-start.sh must follow it." >&2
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
