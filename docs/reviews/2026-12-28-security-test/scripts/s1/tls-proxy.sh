#!/bin/bash
# s1 — TLS and proxy raw probes against the stack proxy on 127.0.0.1:443 (host cabinet.test).
# Read-only: it only sends requests. No secrets printed. Run inside WSL:
#   bash /mnt/c/.../scripts/s1/tls-proxy.sh
set -u
HOST=cabinet.test
IP=127.0.0.1
CA=/root/odc-state/ca/site-ca.crt
sni="-servername $HOST"
line() { echo "===== $* ====="; }

line "1. TLS protocol versions offered"
for proto in ssl3 tls1 tls1_1 tls1_2 tls1_3; do
  out=$(echo | timeout 8 openssl s_client -connect $IP:443 $sni -$proto -CAfile $CA 2>&1)
  if echo "$out" | grep -q "Cipher is\|Protocol  :\|New,"; then
    neg=$(echo "$out" | grep -E "Protocol|Cipher is" | tr '\n' ' ')
    echo "  $proto: ACCEPTED -> $neg"
  else
    echo "  $proto: refused ($(echo "$out" | grep -iE 'no protocols|wrong version|alert|handshake failure|unsupported' | head -1))"
  fi
done

line "2. Negotiated group / cipher / ALPN (TLS1.3 h2)"
echo | timeout 8 openssl s_client -connect $IP:443 $sni -tls1_3 -alpn h2,http/1.1 -CAfile $CA 2>&1 | grep -iE "Protocol|Cipher|ALPN|Negotiated|Server Temp Key|Verify return"

line "3. TLS1.2 cipher enumeration (common weak ones)"
for c in AES128-SHA DES-CBC3-SHA RC4-SHA ECDHE-RSA-AES128-SHA ECDHE-ECDSA-AES128-GCM-SHA256 ECDHE-RSA-AES256-GCM-SHA384; do
  out=$(echo | timeout 6 openssl s_client -connect $IP:443 $sni -tls1_2 -cipher "$c" -CAfile $CA 2>&1)
  echo "$out" | grep -q "Cipher is $c" && echo "  $c: ACCEPTED" || echo "  $c: refused"
done

line "4. Certificate chain and validity"
echo | timeout 8 openssl s_client -connect $IP:443 $sni -CAfile $CA 2>&1 | openssl x509 -noout -subject -issuer -dates -ext subjectAltName 2>/dev/null
echo "  verify:"; echo | timeout 8 openssl s_client -connect $IP:443 $sni -CAfile $CA 2>&1 | grep -i "Verify return code"
echo "  chain depth (s_client -showcerts count):"; echo | timeout 8 openssl s_client -connect $IP:443 $sni -showcerts -CAfile $CA 2>&1 | grep -c "BEGIN CERTIFICATE"

line "5. SNI for another name -> ssl_reject_handshake expected"
echo | timeout 8 openssl s_client -connect $IP:443 -servername evil.test -CAfile $CA 2>&1 | grep -iE "alert|handshake failure|no peer certificate|Verify return|unrecognized" | head -3
echo "  default_server (no SNI):"; echo | timeout 8 openssl s_client -connect $IP:443 -noservername 2>&1 | grep -iE "alert|handshake failure|no peer certificate|unrecognized" | head -3

line "6. Session resumption / tickets"
echo | timeout 8 openssl s_client -connect $IP:443 $sni -tls1_2 -CAfile $CA -reconnect 2>&1 | grep -iE "Reused|New,|Session-ID:" | head -6
echo "  tickets:"; echo | timeout 8 openssl s_client -connect $IP:443 $sni -CAfile $CA 2>&1 | grep -iE "ticket" | head -2

echo "DONE tls"
