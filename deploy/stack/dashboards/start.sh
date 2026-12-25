#!/bin/bash
# The entrypoint of the container `dashboards`: the secrets become variables opensearch_dashboards.yml names, so they stand
# neither in the compose file nor in the arguments of the process.
set -euo pipefail

ODC_DASHBOARDS_PASSWORD="$(< /run/secrets/OpenSearch__DashboardsPassword)"
ODC_DASHBOARDS_COOKIE_PASSWORD="$(< /run/secrets/OpenSearch__DashboardsCookiePassword)"
if [ -z "$ODC_DASHBOARDS_PASSWORD" ] || [ "${#ODC_DASHBOARDS_COOKIE_PASSWORD}" -lt 32 ]; then
    echo "The secrets of Dashboards are missing or too short." >&2
    exit 2
fi

export ODC_DASHBOARDS_PASSWORD ODC_DASHBOARDS_COOKIE_PASSWORD
exec /usr/share/opensearch-dashboards/opensearch-dashboards-docker-entrypoint.sh opensearch-dashboards
