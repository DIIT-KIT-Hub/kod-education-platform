#!/bin/bash
# Which containers of the shared node image ended by a kill lately (was anything not mine hit?), and the state now.
date; uptime; free -m | sed -n 2p
cd /root/odc/deploy/stack && docker compose ps -a --format '{{.Service}} {{.State}} {{.Health}} {{.Status}}'
echo "--- containers of the node image now ---"
docker ps -a --filter ancestor=node:24-bookworm-slim --format '{{.ID}} {{.Names}} {{.Status}} {{.Command}}'
echo "--- kill/die events of that image ---"
timeout 20 docker events --since 4h --until 0s --filter event=kill --filter event=die \
  --format '{{.Time}} {{.Action}} image={{index .Actor.Attributes "image"}} name={{index .Actor.Attributes "name"}} exit={{index .Actor.Attributes "exitCode"}} sig={{index .Actor.Attributes "signal"}}' \
  | grep 'image=node' | grep -v 'exit=0 ' | tail -20
echo "--- iptables of the script ---"; iptables -S | grep -ci egress
