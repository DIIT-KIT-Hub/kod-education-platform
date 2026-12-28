#!/bin/bash
# Once: the state folder and the npm package of Playwright (no install scripts; the browsers are the image's).
set -eu
S=/root/pen-state/s3c
mkdir -p $S/out $S/node
[ -f $S/demo-data.json ] || cp /root/pen-state/demo-data.json $S/
docker image inspect mcr.microsoft.com/playwright:v1.66.1-noble --format '{{index .RepoDigests 0}} {{.Size}}'
docker run --rm --memory 512m -v $S/node:/n -w /n mcr.microsoft.com/playwright:v1.66.1-noble \
    sh -c 'npm install --ignore-scripts --no-audit --no-fund --silent playwright@1.66.1; ls /ms-playwright; ls node_modules'
