#!/bin/bash
echo "== egress script present?"; ls -la /root/odc/deploy/stack/stack-egress.sh 2>/dev/null | awk '{print $9}'
echo "== nft ruleset (odc / egress chains)"; nft list ruleset 2>/dev/null | grep -iE "odc|egress|drop|reject|169.254|chain" | head -20 || echo "nft: none/denied"
echo "== iptables filter OUTPUT/DOCKER"; iptables -S 2>/dev/null | grep -iE "DROP|REJECT|169.254|odc" | head -15 || echo "iptables: none/denied"
echo "== does web container reach metadata?"; cd /root/odc/deploy/stack && docker compose exec -T web sh -c 'timeout 3 wget -qO- http://169.254.169.254/ 2>&1 | head -c 80; echo " [exit $?]"' 2>&1 | head -3
