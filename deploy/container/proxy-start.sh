#!/bin/sh
# Starts the trial's nginx with the rules of deploy/nginx/odc.conf — that very file, so the trial has every limit and
# header of production. Only what a container has otherwise is changed: the name, the address of the cabinet
# (ODC_CABINET_ADDRESS: its own in the trial's network), IPv6 (the trial's network has none) and the access log (to the
# container's output). A sample these changes no longer fit stops the start instead of running with half of them.
set -eu

sample=/etc/odc/odc.conf.sample
target=/etc/nginx/conf.d/odc.conf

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

# The cabinet is named by its address in the trial's network and never by a name. A name is asked of Docker's DNS server
# (127.0.0.11), which passes one it does not know yet to the resolver of the machine: right after a restart of Docker a
# proxy that is up before the cabinet is registered may be answered with an address of the internet and send requests
# with their cookies there in plain HTTP (found live in the stack, 2026-12-26).
if ! ipv4 "${ODC_CABINET_ADDRESS:-}"; then
    echo "ODC_CABINET_ADDRESS must be an IPv4 address, never a name." >&2
    exit 2
fi

# The trial is one process, so both upstreams lead to it.
sed \
    -e "s/odc\.example\.gov\.ua/$ODC_HOST/g" \
    -e "s/^    server 127\.0\.0\.1:5000;\$/    server $ODC_CABINET_ADDRESS:8080;/" \
    -e '/^ *listen \[::\]:/d' \
    -e 's#/var/log/nginx/odc\.access\.log#/var/log/nginx/access.log#' \
    "$sample" > "$target"

grep -q "^    server_name $ODC_HOST;\$" "$target"
test "$(grep -cxF "    server $ODC_CABINET_ADDRESS:8080;" "$target")" -eq 2
grep -q '{ proxy_pass http://odc_auth; }$' "$target"
grep -q '^    access_log /var/log/nginx/access\.log odc;$' "$target"
if grep -q '^ *server 127\.0\.0\.1:5000;' "$target"; then
    echo "deploy/nginx/odc.conf changed: proxy-start.sh must follow it." >&2
    exit 2
fi
# Nothing of the configuration asks a name server: no resolver, and every server of an upstream is an address.
if grep -q -e '^ *resolver ' -e ' resolve;' "$target" \
    || grep -E '^ +server [^ ;]+;' "$target" | grep -q -v -E '^ +server ([0-9]{1,3}\.){3}[0-9]{1,3}:[0-9]+;$'; then
    echo "The proxy's configuration names a server by a name: deploy/nginx/odc.conf changed, proxy-start.sh must follow it." >&2
    exit 2
fi

nginx -t
exec nginx -g 'daemon off;'
