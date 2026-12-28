#!/bin/bash
# Less memory for the checks that upload nothing: the scanner, its definitions and the processing service are away.
cd /root/odc/deploy/stack; docker compose stop clamd freshclam processing 2>&1 | tail -3; free -m | sed -n 2p
