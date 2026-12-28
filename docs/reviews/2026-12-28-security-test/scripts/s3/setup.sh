#!/bin/bash
# Prepares the state folder of the stream and shows the containers (names and states only).
mkdir -p /root/pen-state/s3 && cp -n /root/pen-state/demo-data.json /root/pen-state/s3/
ls -la /root/pen-state /root/pen-state/s3 | awk '{print $1,$5,$9}'
docker ps --format '{{.Names}} {{.Status}}'
free -m | head -2
cd /root/odc && git log --oneline -1
