#!/bin/bash
# runs resp.mjs on the live network with CA + a backplane connstr secret mounted. usage: resp-run.sh {web|worker|auth}
ROLE="${1:-web}"
docker run --rm --network odc-stack_live --memory 256m \
  -v /root/odc-state/ca/ca.crt:/ca/ca.crt:ro \
  -v "/root/odc-state/secrets/$ROLE/Realtime__Redis__ConnectionString:/cs:ro" \
  -v /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/resp.mjs:/resp.mjs:ro \
  node:24-bookworm-slim node /resp.mjs /cs
