#!/bin/sh
# Limits where the containers of the stack may connect outside it. Docker limits nothing: a container in a network that
# is not "internal" reaches the internet, the local network and the machine itself. Run as root on the Docker host, after
# "docker compose up" (the bridges must exist) and again whenever the networks were created anew:
#
#   sh stack-egress.sh apply      sh stack-egress.sh show      sh stack-egress.sh check      sh stack-egress.sh remove
#
# What it lets through, per network of compose.yaml (docs/STACK.md):
#
#   egress-auth     identity providers, directories over TLS, the check of breached passwords:     ODC_EGRESS_AUTH_PORTS
#   egress-web      the trust service providers, the publisher of the trust list:                  ODC_EGRESS_WEB_PORTS
#   egress-worker   the mail server, webhooks, push services, time-stamps:                         ODC_EGRESS_WORKER_PORTS
#   egress-gateway  Telegram (only with the profile "gateway"):                                    ODC_EGRESS_GATEWAY_PORTS
#   egress-validation  the trusted lists of the EU, the authorities of certificates (profile "validation"): ODC_EGRESS_VALIDATION_PORTS
#   egress-av       the mirrors of the malware definitions:                                        ODC_EGRESS_AV_PORTS
#   every other network that is not "internal" (edge, egress-dashboards, egress-forward, a companion's): nothing. They
#   exist so that a port is published, and Docker translates no address of theirs; without a rule a packet of theirs
#   still left the machine with the container's address, to whatever network routes it (W4A-06)
#
# and never a private, link-local or otherwise special address (the cloud's metadata at 169.254.169.254 among them). The
# machine itself is closed to every network of the stack, the internal ones and the proxy's too: the gateway of each is
# an address of the machine, where its SSH, its databases and whatever else listens on every address would answer a
# container (security test of 2026-12-28, S11-01). One exception: ODC_EGRESS_PRIVATE lists "address:port" pairs (space
# separated) a container may reach although private, such as a mail server or a directory of the organization's own
# network.
#
# The rules stand in chains of their own (ODC-EGRESS in DOCKER-USER, ODC-EGRESS-HOST in INPUT), so "remove" takes away
# exactly what "apply" added. "apply" builds the new rules beside the old ones and then puts them in their place, so a
# second "apply" leaves no moment without rules, also after one that was cut off at any step: it first finishes what
# that one had put in force (W4A-03: it used to take those rules away and build with nothing in force). They do not survive a reboot, a restart of Docker that makes its chains
# anew, or networks created anew (their bridges get new names): odc-stack-egress.service beside this file applies them
# after docker.service, and "check" (exit 1 with the reason) tells a monitor that they are not in force for every
# network the project has now, or that a rule stands before them (W4A-07: whatever is accepted there never reaches
# them). Between the start of Docker and the unit the containers that start by themselves run for
# a moment without the rules. IPv4 only: the networks of the stack have no IPv6 (StackSamplesTests holds that).
#
# COMPOSE_PROJECT_NAME and the ODC_EGRESS_* lists are taken from .env beside this script, where Compose and the unit find
# them, unless the shell sets them: run by hand without the file, "apply" forgot the exceptions (review R8-E05). "check"
# compares the rules in force with the same lists.
set -eu

here="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"

# setting NAME: what the shell says, else the last line of .env with this name, without quotes, a remark or the end of a
# line made in Windows. The file is read, never run.
setting() {
    if eval "[ -n \"\${$1+set}\" ]"; then
        eval "printf '%s' \"\${$1}\""
    elif [ -r "$here/.env" ]; then
        sed -n "s/^[[:space:]]*$1=[[:space:]]*//p" "$here/.env" | tail -n 1 | tr -d '\r' \
            | sed -e "s/^\"\([^\"]*\)\".*/\1/;t" -e "s/^'\([^']*\)'.*/\1/;t" -e 's/^#.*//' -e 's/[[:space:]]#.*//' -e 's/[[:space:]]*$//'
    fi
}

project="$(setting COMPOSE_PROJECT_NAME)"
project="${project:-odc-stack}"
auth_ports="$(setting ODC_EGRESS_AUTH_PORTS)"
auth_ports="${auth_ports:-443,636,8443}"
web_ports="$(setting ODC_EGRESS_WEB_PORTS)"
web_ports="${web_ports:-80,443,8080,43221,43222}"
worker_ports="$(setting ODC_EGRESS_WORKER_PORTS)"
worker_ports="${worker_ports:-80,443,465,587,8443}"
gateway_ports="$(setting ODC_EGRESS_GATEWAY_PORTS)"
gateway_ports="${gateway_ports:-443}"
validation_ports="$(setting ODC_EGRESS_VALIDATION_PORTS)"
validation_ports="${validation_ports:-80,443}"
av_ports="$(setting ODC_EGRESS_AV_PORTS)"
av_ports="${av_ports:-443}"
private="$(setting ODC_EGRESS_PRIVATE)"
chain=ODC-EGRESS
host_chain=ODC-EGRESS-HOST
# The chains "apply" fills; it names the new ones here until they take the place of the old.
into="$chain"
into_host="$host_chain"

# Addresses no container of the stack has any business with (RFC 6890).
special="0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.0.2.0/24 192.168.0.0/16 198.18.0.0/15 198.51.100.0/24 203.0.113.0/24 224.0.0.0/4 240.0.0.0/4"

# The bridge of a network by its full name, or nothing when the network does not exist.
bridge_named() {
    id="$(docker network inspect --format '{{.Id}}' "$1" 2>/dev/null)" || return 0
    name="$(docker network inspect --format '{{index .Options "com.docker.network.bridge.name"}}' "$1" 2>/dev/null || true)"
    if [ -n "$name" ]; then
        echo "$name"
    else
        echo "br-$(echo "$id" | cut -c1-12)"
    fi
}

# The bridge of a network of the stack, or nothing when the network does not exist.
bridge_of() {
    bridge_named "${project}_$1"
}

# The networks of the project by their full names; ends the script when there is none.
networks_of_project() {
    networks="$(docker network ls --filter "label=com.docker.compose.project=$project" --format '{{.Name}}')"
    if [ -z "$networks" ]; then
        echo "The project $project has no networks: is COMPOSE_PROJECT_NAME right, and is the stack up?" >&2
        exit 1
    fi
}

# Whether a network, by its full name, is one whose ports this script names.
has_ports() {
    case "$1" in
        "${project}_egress-auth" | "${project}_egress-web" | "${project}_egress-worker" | "${project}_egress-gateway" | "${project}_egress-validation" | "${project}_egress-av") return 0 ;;
        *) return 1 ;;
    esac
}

# Whether Docker itself lets nothing of a network out, by its full name.
is_internal() {
    [ "$(docker network inspect --format '{{.Internal}}' "$1" 2>/dev/null)" = "true" ]
}

# Closes the machine itself to every network of the stack: a new connection from a container to an address of the
# machine is refused, whatever the network. Answers to what the machine began (a published port, a health check) pass.
close_host() {
    networks_of_project
    for network in $networks; do
        bridge="$(bridge_named "$network")"
        if [ -n "$bridge" ]; then
            iptables -w -A "$into_host" -i "$bridge" -m conntrack --ctstate NEW -j REJECT --reject-with icmp-admin-prohibited
        fi
    done
}

# Closes the way out of every network that is not internal and has no ports of its own: what leaves its bridge is
# refused. What stays on the bridge (the proxy asking the web process) and the answers to what came in pass.
close_others() {
    networks_of_project
    for network in $networks; do
        if has_ports "$network" || is_internal "$network"; then
            continue
        fi

        bridge="$(bridge_named "$network")"
        if [ -n "$bridge" ]; then
            iptables -w -A "$into" -i "$bridge" ! -o "$bridge" -j REJECT --reject-with icmp-admin-prohibited
            echo "$network ($bridge): nothing"
        fi
    done
}

# Whether a chain is the first rule of another: a rule before it decides first.
leads() {
    [ "$(iptables -w -S "$1" 1 2>/dev/null)" = "-A $1 -j $2" ]
}

# Finishes an "apply" that was cut off after it had put its new chain in force: the old one goes and the new one takes
# its name, as "apply" would have done. A new chain nothing leads to yet is taken away. So the rules in force stay in
# force whatever the step the earlier run ended at.
settle() {
    if iptables -w -C "$1" -j "$2-NEW" 2>/dev/null; then
        while iptables -w -D "$1" -j "$2" 2>/dev/null; do :; done
        iptables -w -F "$2" 2>/dev/null || true
        iptables -w -X "$2" 2>/dev/null || true
        iptables -w -E "$2-NEW" "$2"
    else
        iptables -w -F "$2-NEW" 2>/dev/null || true
        iptables -w -X "$2-NEW" 2>/dev/null || true
    fi
}

# Takes a pair of chains out of the tables, whether or not they are there: the one of DOCKER-USER, then the one of INPUT.
drop() {
    iptables -w -D DOCKER-USER -j "$1" 2>/dev/null || true
    iptables -w -D INPUT -j "$2" 2>/dev/null || true
    for name in "$1" "$2"; do
        iptables -w -F "$name" 2>/dev/null || true
        iptables -w -X "$name" 2>/dev/null || true
    done
}

# Takes the rules of the stack away, and what an "apply" that was cut off left.
remove() {
    drop "$chain" "$host_chain"
    drop "$chain-NEW" "$host_chain-NEW"
}

# Whether the rules in force of one network are those of the settings: its ports, every exception and no other one.
as_set() {
    bridge="$(bridge_of "$1")"
    if [ -z "$bridge" ]; then
        return 0
    fi

    expected=1
    for pair in $private; do
        iptables -w -C "$chain" -i "$bridge" -p tcp -d "${pair%:*}" --dport "${pair##*:}" -j RETURN 2>/dev/null || return 1
        expected=$((expected + 1))
    done

    iptables -w -C "$chain" -i "$bridge" -p tcp -m multiport --dports "$2" -j RETURN 2>/dev/null || return 1
    [ "$(iptables -w -S "$chain" | grep -c -- "-i $bridge .*-j RETURN")" -eq "$expected" ]
}

# Tells whether the rules are in force for every network the project has now: exit 1 with the reason otherwise.
check() {
    iptables -w -C DOCKER-USER -j "$chain" 2>/dev/null || { echo "The rules of the stack are not applied: DOCKER-USER does not lead to $chain." >&2; exit 1; }
    iptables -w -C INPUT -j "$host_chain" 2>/dev/null || { echo "The rules of the stack are not applied: INPUT does not lead to $host_chain." >&2; exit 1; }
    leads DOCKER-USER "$chain" || { echo "A rule stands before the rules of the stack in DOCKER-USER: what it accepts never reaches them. Take it away or run \"stack-egress.sh apply\" again." >&2; exit 1; }
    leads INPUT "$host_chain" || { echo "A rule stands before the rules of the stack in INPUT: what it accepts never reaches them. Take it away or run \"stack-egress.sh apply\" again." >&2; exit 1; }
    networks_of_project

    closed="$(iptables -w -S "$host_chain")"
    for network in $networks; do
        bridge="$(bridge_named "$network")"
        if [ -n "$bridge" ] && ! echo "$closed" | grep -q -- "-i $bridge "; then
            echo "The network $network ($bridge) was created after the rules: run \"stack-egress.sh apply\" again." >&2
            exit 1
        fi
    done

    ways="$(iptables -w -S "$chain")"
    for network in $networks; do
        if is_internal "$network"; then
            continue
        fi

        bridge="$(bridge_named "$network")"
        if [ -n "$bridge" ] && ! echo "$ways" | grep -q -e "-i $bridge -j REJECT" -e "-i $bridge ! -o $bridge -j REJECT"; then
            echo "The network $network ($bridge) has no rule of its way out: run \"stack-egress.sh apply\" again." >&2
            exit 1
        fi
    done

    if ! as_set egress-auth "$auth_ports" || ! as_set egress-web "$web_ports" || ! as_set egress-worker "$worker_ports" \
        || ! as_set egress-gateway "$gateway_ports" || ! as_set egress-validation "$validation_ports" || ! as_set egress-av "$av_ports"; then
        echo "The rules in force are not those of the settings (ODC_EGRESS_* of the shell and of $here/.env): run \"stack-egress.sh apply\" again." >&2
        exit 1
    fi

    echo "The rules of the stack are in force."
}

# The rules of one network: its bridge and the TCP ports it may call (empty: none).
allow() {
    bridge="$(bridge_of "$1")"
    if [ -z "$bridge" ]; then
        echo "The network ${project}_$1 does not exist: skipped." >&2
        return 0
    fi

    for pair in $private; do
        iptables -w -A "$into" -i "$bridge" -p tcp -d "${pair%:*}" --dport "${pair##*:}" -j RETURN
    done

    for range in $special; do
        iptables -w -A "$into" -i "$bridge" -d "$range" -j REJECT --reject-with icmp-admin-prohibited
    done

    if [ -n "$2" ]; then
        iptables -w -A "$into" -i "$bridge" -p tcp -m multiport --dports "$2" -j RETURN
    fi

    iptables -w -A "$into" -i "$bridge" -j REJECT --reject-with icmp-admin-prohibited
    echo "${project}_$1 ($bridge): ${2:-nothing}"
}

case "${1:-}" in
    apply)
        iptables -w -n -L DOCKER-USER >/dev/null 2>&1 || { echo "There is no DOCKER-USER chain: is Docker running with iptables?" >&2; exit 1; }
        # The new rules are built beside the ones in force and put before them; only then do the old ones go and the new
        # take their names. A failure on the way leaves the old rules as they were.
        settle DOCKER-USER "$chain"
        settle INPUT "$host_chain"
        into="$chain-NEW"
        into_host="$host_chain-NEW"
        iptables -w -N "$into"
        iptables -w -N "$into_host"
        # Answers to what came in through the published port, and to what was let out.
        iptables -w -A "$into" -m conntrack --ctstate RELATED,ESTABLISHED -j RETURN
        allow egress-auth "$auth_ports"
        allow egress-web "$web_ports"
        allow egress-worker "$worker_ports"
        allow egress-gateway "$gateway_ports"
        allow egress-validation "$validation_ports"
        allow egress-av "$av_ports"
        close_others
        close_host
        iptables -w -I DOCKER-USER 1 -j "$into"
        iptables -w -I INPUT 1 -j "$into_host"
        drop "$chain" "$host_chain"
        iptables -w -E "$into" "$chain"
        iptables -w -E "$into_host" "$host_chain"
        ;;
    check)
        check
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
        echo "Usage: stack-egress.sh apply|show|check|remove" >&2
        exit 2
        ;;
esac
