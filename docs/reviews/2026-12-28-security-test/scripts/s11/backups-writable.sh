#!/bin/bash
# Which processes could change the backups and the copies of the audit chain's checkpoints? test -w only: nothing is written.
cd /root/odc/deploy/stack || exit 1
for s in auth web worker; do
  docker compose exec -T "$s" sh -c 'for p in /var/backups/odc /var/backups/odc/audit /var/backups/odc/audit/chain; do [ -d "$p" ] || { echo "'$s' $p absent"; continue; }; [ -w "$p" ] && w=writable || w=read-only; echo "'$s' $p $w $(stat -c "%a %u" "$p") entries=$(ls "$p" | wc -l)"; done'
done
