#!/bin/bash
# Runs one browser script of stream s3c. usage: run-browser.sh SCRIPT [ARGS...]   (MEM=900m by default)
# The certificate: Chromium is told the hash of the site's own public key, nothing else is let through; Node trusts the authority.
set -eu
S=/root/pen-state/s3c
script="$1"; shift
dir="$(dirname "$(readlink -f "$script")")"
spki="$(echo | openssl s_client -connect 127.0.0.1:443 -servername cabinet.test 2>/dev/null | openssl x509 -pubkey -noout \
    | openssl pkey -pubin -outform der | openssl dgst -sha256 -binary | base64)"
docker rm -f s3c-browser >/dev/null 2>&1 || true
exec docker run --rm --init --name s3c-browser --network host --add-host cabinet.test:127.0.0.1 --add-host evil.test:127.0.0.1 \
    --ipc=host --memory "${MEM:-900m}" --memory-swap "${SWAP:-1500m}" --shm-size 256m \
    -e SPKI="$spki" -e NODE_EXTRA_CA_CERTS=/ca.crt --env-file /root/pen-state/tool.env \
    -v /root/odc-state/ca/site-ca.crt:/ca.crt:ro -v /root/odc/tools/DemoData:/tool:ro \
    -v "$dir":/scripts:ro -v $S/node/node_modules:/node_modules:ro \
    -v $S:/state -v $S/out:/out \
    mcr.microsoft.com/playwright:v1.66.1-noble timeout "${LIMIT:-540}" node "/scripts/$(basename "$script")" "$@"
