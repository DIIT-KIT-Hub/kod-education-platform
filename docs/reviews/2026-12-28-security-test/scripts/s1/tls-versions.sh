#!/bin/bash
CA=/root/odc-state/ca/site-ca.crt
for p in tls1 tls1_1 tls1_2 tls1_3; do
  r=$(echo | timeout 8 openssl s_client -connect 127.0.0.1:443 -servername cabinet.test -$p -CAfile "$CA" 2>&1)
  cipher=$(printf '%s\n' "$r" | grep -i "Cipher is" | head -1 | sed 's/^ *//')
  proto=$(printf '%s\n' "$r" | grep -i "Protocol  :" | head -1 | sed 's/^ *//')
  alert=$(printf '%s\n' "$r" | grep -io "alert number [0-9]*" | head -1)
  errmsg=$(printf '%s\n' "$r" | grep -io "no protocols available\|unsupported protocol\|wrong version number" | head -1)
  echo "$p :: proto=[$proto] cipher=[$cipher] alert=[$alert] err=[$errmsg]"
done
