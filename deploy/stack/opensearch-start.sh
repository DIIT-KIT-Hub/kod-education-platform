#!/bin/bash
# Starts OpenSearch with a read-only root file system. The security plugin reads certificates only from under the folder of
# the configuration, and OpenSearch writes its keystore there, so that folder is put together in memory at every start: the
# image's own files, opensearch.yml and the certificates (tls/). The image's entry point is passed by, so neither its
# demonstration certificates and accounts nor its performance analyzer can come in.
set -euo pipefail
umask 077

home=/usr/share/opensearch
conf=/run/opensearch/config

rm -rf "$conf"
mkdir -p "$conf"
cp -r "$home/config/." "$conf/"
rm -rf "$conf/tls"
mkdir "$conf/tls"
cp /etc/odc/opensearch.yml "$conf/opensearch.yml"
cp /etc/odc/tls/* "$conf/tls/"
chmod -R u+w "$conf"

export OPENSEARCH_HOME="$home" OPENSEARCH_PATH_CONF="$conf"
exec "$home/bin/opensearch"
