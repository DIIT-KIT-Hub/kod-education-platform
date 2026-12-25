#!/bin/sh
# Gives the log store its accounts, templates and policies. Run by a container of its own (`opensearch-init`: the image of
# OpenSearch with this script as its entrypoint) once the node answers, before Fluent Bit starts; running it again changes
# nothing but the passwords, which become those of the secrets.
#
# Mounts (read-only):
#   /odc                      this folder
#   /run/tls/ca.crt           the certification authority of the stack
#   /run/tls/admin.crt|.key   the administrator's certificate, CN=opensearch-admin, the key in PKCS#8
#   /run/secrets/OpenSearch__IngestPassword, OpenSearch__ReaderPassword, OpenSearch__DashboardsPassword
# It needs a writable /tmp and the internal network `logs`, nothing else. It prints no secret.
set -eu
umask 077

host="${ODC_OPENSEARCH_HOST:-opensearch}"
node="https://$host:9200"

# read_secret NAME: a missing or empty secret stops the script, never becomes an empty password.
read_secret() {
    value="$(cat "/run/secrets/$1")"
    if [ -z "$value" ]; then
        echo "The secret $1 is empty." >&2
        exit 2
    fi
    printf '%s' "$value"
}

# call METHOD PATH [FILE]: the answer's body goes to /tmp/answer, its status to the output.
call() {
    if [ $# -gt 2 ]; then
        set -- -X "$1" -H 'Content-Type: application/json' --data-binary "@$3" "$node$2"
    else
        set -- -X "$1" "$node$2"
    fi
    curl --silent --show-error --max-time 60 --cacert /run/tls/ca.crt --cert /run/tls/admin.crt --key /run/tls/admin.key \
        --output /tmp/answer --write-out '%{http_code}' "$@"
}

# must STATUS WHAT: stops on anything but success.
must() {
    case "$1" in
        200 | 201) echo "$2: done." ;;
        *)
            echo "$2: the answer was $1." >&2
            cat /tmp/answer >&2
            exit 1
            ;;
    esac
}

# The node answers this before it has any account; `strict` would wait for what this script is about to do.
attempt=0
until curl --silent --fail --max-time 5 --cacert /run/tls/ca.crt --output /dev/null "$node/_plugins/_security/health?mode=lenient"; do
    attempt=$((attempt + 1))
    if [ "$attempt" -ge 60 ]; then
        echo "OpenSearch does not answer at $node." >&2
        exit 1
    fi
    sleep 5
done

# securityadmin replaces ${envbc.NAME} in internal_users.yml by the bcrypt hash of the variable.
ODC_INGEST_PASSWORD="$(read_secret OpenSearch__IngestPassword)"
ODC_READER_PASSWORD="$(read_secret OpenSearch__ReaderPassword)"
ODC_DASHBOARDS_PASSWORD="$(read_secret OpenSearch__DashboardsPassword)"
export ODC_INGEST_PASSWORD ODC_READER_PASSWORD ODC_DASHBOARDS_PASSWORD
/usr/share/opensearch/plugins/opensearch-security/tools/securityadmin.sh \
    -cd /odc/security -rev -icl -h "$host" -p 9200 \
    -cacert /run/tls/ca.crt -cert /run/tls/admin.crt -key /run/tls/admin.key
unset ODC_INGEST_PASSWORD ODC_READER_PASSWORD ODC_DASHBOARDS_PASSWORD

for name in odc-logs-app odc-logs-infra; do
    must "$(call PUT "/_index_template/$name" "/odc/templates/$name.json")" "The template $name"

    # A policy that exists is replaced only by naming the version it replaces.
    policy="/_plugins/_ism/policies/$name"
    status="$(call GET "$policy")"
    if [ "$status" = 200 ]; then
        number="$(grep -o '"_seq_no":[0-9]*' /tmp/answer | head -n 1 | cut -d : -f 2)"
        term="$(grep -o '"_primary_term":[0-9]*' /tmp/answer | head -n 1 | cut -d : -f 2)"
        policy="$policy?if_seq_no=$number&if_primary_term=$term"
    elif [ "$status" != 404 ]; then
        must "$status" "Reading the policy $name"
    fi
    must "$(call PUT "$policy" "/odc/policies/$name.json")" "The policy $name"

    # An index made before its policy (Fluent Bit was started first) would live for ever. One that has a policy keeps it;
    # with no index at all the answer is an error, and there is nothing to do.
    printf '{"policy_id":"%s"}' "$name" > /tmp/add
    status="$(call POST "/_plugins/_ism/add/$name-*" /tmp/add)"
    echo "The policy $name on the indexes that have none: $status."
done

# The store keeps no copy of what people searched for. Not needed for the logs, so a refusal stops nothing.
printf '{"persistent":{"search.insights.top_queries.latency.enabled":false,"search.insights.top_queries.cpu.enabled":false,"search.insights.top_queries.memory.enabled":false}}' > /tmp/settings
echo "The list of slow searches switched off: $(call PUT /_cluster/settings /tmp/settings)."
rm -f /tmp/answer /tmp/add /tmp/settings
echo "The log store is ready."
