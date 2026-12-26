#!/bin/sh
# Limits where the containers of the stack may connect outside it. Docker limits nothing: a container in a network that
# is not "internal" reaches the internet, the local network and the machine itself. Run as root on the Docker host, after
# "docker compose up" (the bridges must exist) and again whenever the networks were created anew:
#
#   sh stack-egress.sh apply      sh stack-egress.sh show      sh stack-egress.sh remove
#
# What it lets through, per network of compose.yaml (docs/STACK.md):
#
#   egress-auth     identity providers, directories over TLS, the check of breached passwords:     ODC_EGRESS_AUTH_PORTS
#   egress-web      the trust service providers, the publisher of the trust list:                  ODC_EGRESS_WEB_PORTS
#   egress-worker   the mail server, webhooks, push services, Telegram, time-stamps:               ODC_EGRESS_WORKER_PORTS
#   egress-av       the mirrors of the malware definitions:                                        ODC_EGRESS_AV_PORTS
#   egress-dashboards  nothing: the network exists only so that the port on the loopback is published
#
# and never a private, link-local or otherwise special address (the cloud's metadata at 169.254.169.254 among them), nor
# the machine itself. One exception: ODC_EGRESS_PRIVATE lists "address:port" pairs (space separated) a container may
# reach although private, such as a mail server or a directory of the organization's own network.
#
# The rules stand in chains of their own (ODC-EGRESS in DOCKER-USER, ODC-EGRESS-HOST in INPUT), so "remove" takes away
# exactly what "apply" added. They do not survive a reboot: call "apply" from a unit ordered after docker.service.
# IPv4 only: the networks of the stack have no IPv6.
set -eu

project="${COMPOSE_PROJECT_NAME:-odc-stack}"
auth_ports="${ODC_EGRESS_AUTH_PORTS:-443,636,8443}"
web_ports="${ODC_EGRESS_WEB_PORTS:-80,443,8080,43221,43222}"
worker_ports="${ODC_EGRESS_WORKER_PORTS:-80,443,465,587,8443}"
av_ports="${ODC_EGRESS_AV_PORTS:-443}"
private="${ODC_EGRESS_PRIVATE:-}"
chain=ODC-EGRESS
host_chain=ODC-EGRESS-HOST

# Addresses no container of the stack has any business with (RFC 6890).
special="0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.0.2.0/24 192.168.0.0/16 198.18.0.0/15 198.51.100.0/24 203.0.113.0/24 224.0.0.0/4 240.0.0.0/4"

# The bridge of a network of the stack, or nothing when the network does not exist.
bridge_of() {
    id="$(docker network inspect --format '{{.Id}}' "${project}_$1" 2>/dev/null)" || return 0
    name="$(docker network inspect --format '{{index .Options "com.docker.network.bridge.name"}}' "${project}_$1" 2>/dev/null || true)"
    if [ -n "$name" ]; then
        echo "$name"
    else
        echo "br-$(echo "$id" | cut -c1-12)"
    fi
}

# Takes the chains out of the tables, whether or not they are there.
remove() {
    iptables -w -D DOCKER-USER -j "$chain" 2>/dev/null || true
    iptables -w -D INPUT -j "$host_chain" 2>/dev/null || true
    for name in "$chain" "$host_chain"; do
        iptables -w -F "$name" 2>/dev/null || true
        iptables -w -X "$name" 2>/dev/null || true
    done
}

# The rules of one network: its bridge and the TCP ports it may call (empty: none).
allow() {
    bridge="$(bridge_of "$1")"
    if [ -z "$bridge" ]; then
        echo "The network ${project}_$1 does not exist: skipped." >&2
        return 0
    fi

    for pair in $private; do
        iptables -w -A "$chain" -i "$bridge" -p tcp -d "${pair%:*}" --dport "${pair##*:}" -j RETURN
    done

    for range in $special; do
        iptables -w -A "$chain" -i "$bridge" -d "$range" -j REJECT --reject-with icmp-admin-prohibited
    done

    if [ -n "$2" ]; then
        iptables -w -A "$chain" -i "$bridge" -p tcp -m multiport --dports "$2" -j RETURN
    fi

    iptables -w -A "$chain" -i "$bridge" -j REJECT --reject-with icmp-admin-prohibited
    # The machine itself: its SSH, its databases, the Docker socket's neighbours.
    iptables -w -A "$host_chain" -i "$bridge" -m conntrack --ctstate NEW -j REJECT --reject-with icmp-admin-prohibited
    echo "${project}_$1 ($bridge): ${2:-nothing}"
}

case "${1:-}" in
    apply)
        iptables -w -n -L DOCKER-USER >/dev/null 2>&1 || { echo "There is no DOCKER-USER chain: is Docker running with iptables?" >&2; exit 1; }
        remove
        iptables -w -N "$chain"
        iptables -w -N "$host_chain"
        # Answers to what came in through the published port, and to what was let out.
        iptables -w -A "$chain" -m conntrack --ctstate RELATED,ESTABLISHED -j RETURN
        allow egress-auth "$auth_ports"
        allow egress-web "$web_ports"
        allow egress-worker "$worker_ports"
        allow egress-av "$av_ports"
        allow egress-dashboards ""
        iptables -w -I DOCKER-USER 1 -j "$chain"
        iptables -w -I INPUT 1 -j "$host_chain"
        ;;
    remove)
        remove
        echo "The rules of the stack are removed."
        ;;
    show)
        iptables -w -n -v -L "$chain" 2>/dev/null || echo "No rules of the stack are applied."
        iptables -w -n -v -L "$host_chain" 2>/dev/null || true
        ;;
    *)
        echo "Usage: stack-egress.sh apply|show|remove" >&2
        exit 2
        ;;
esac
