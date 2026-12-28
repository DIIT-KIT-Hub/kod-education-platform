#!/bin/bash
# S4 baseline: what runs, egress rules, host listeners. Read-only.
set +e
cd /root/odc/deploy/stack 2>/dev/null
echo "===== docker compose ps ====="
docker compose ps --format '{{.Name}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}' 2>&1
echo
echo "===== docker ps (all, names+status) ====="
docker ps -a --format '{{.Names}}\t{{.Image}}\t{{.Status}}' 2>&1
echo
echo "===== host TCP listeners (ss -ltnp) ====="
ss -ltnp 2>&1 | head -60
echo
echo "===== egress chains (iptables) ====="
iptables -w -n -L ODC-EGRESS -v 2>&1 | head -40
echo "--- host chain ---"
iptables -w -n -L ODC-EGRESS-HOST -v 2>&1 | head -20
echo "--- DOCKER-USER head ---"
iptables -w -n -L DOCKER-USER -v 2>&1 | head -10
echo
echo "===== docker networks ====="
docker network ls --format '{{.Name}}\t{{.Driver}}\t{{.Scope}}' 2>&1 | grep -i odc
echo
echo "===== .env keys present (names only) ====="
sed -n 's/^\([A-Z_][A-Z0-9_]*\)=.*/\1/p' /root/odc/deploy/stack/.env 2>&1
