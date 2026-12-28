#!/bin/bash
# Runs amqp.mjs inside a container on the bus network with CA + a secret password mounted read-only.
# usage: amqp-run.sh USER {web|worker} ACTION [a1] [a2]   (BODY env passed through)
U="$1"; ROLE="$2"; shift 2
docker run --rm --network odc-stack_bus --memory 256m \
  -e BODY="${BODY:-}" -e BIG="${BIG:-}" \
  -v /root/odc-state/ca/ca.crt:/ca/ca.crt:ro \
  -v "/root/odc-state/secrets/$ROLE/Broker__Password:/pw:ro" \
  -v /mnt/c/Users/hlib.shpuryk/Documents/kod-education-platform/docs/reviews/2026-12-28-security-test/scripts/w4a/amqp.mjs:/amqp.mjs:ro \
  node:24-bookworm-slim node /amqp.mjs "$U" /pw "$@"
