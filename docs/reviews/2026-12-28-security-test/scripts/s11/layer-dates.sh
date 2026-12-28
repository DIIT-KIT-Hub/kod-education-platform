#!/bin/bash
# Read-only: when the operating system's packages of both built images were installed, compared with the program's own layers.
for i in odc:stack odc-processing:stack; do
  echo "== $i, image created $(docker image inspect -f '{{.Created}}' "$i")"
  docker history --no-trunc --format '{{.CreatedAt}} | {{.Size}} | {{.CreatedBy}}' "$i" | cut -c1-150 | grep -E 'RUN|COPY' | head -8
done
