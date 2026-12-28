#!/bin/bash
# S4 Valkey: ACL enforcement + protected-mode. Throwaway valkey-cli on the live network.
# Password read from the mounted secret inside the container; never printed.
set +e
cd /root/odc/deploy/stack
echo "== users.acl rule (hashes masked) =="
sed -E 's/#([0-9a-f]{8})[0-9a-f]+/#\1<redacted-hash>/g' /root/odc-state/valkey/users.acl 2>&1

echo; echo "== valkey.conf (settings) =="
grep -vE '^\s*#|^\s*$' /root/odc/deploy/stack/valkey/valkey.conf 2>&1

echo; echo "== live command enforcement as odc_web =="
docker run --rm --network odc-stack_live --memory 128m \
  -v /root/odc-state:/state:ro \
  --entrypoint sh valkey/valkey:9.2.2-alpine -c '
  CS=$(cat /state/secrets/web/Realtime__Redis__ConnectionString)
  U=$(printf "%s" "$CS" | sed -E "s/.*user=([^,]+).*/\1/")
  P=$(printf "%s" "$CS" | sed -E "s/.*password=([^,]+).*/\1/")
  export REDISCLI_AUTH="$P"
  cli() { valkey-cli --tls --cacert /state/ca/ca.crt --sni valkey -h valkey -p 6379 --user "$U" "$@" 2>&1; }
  echo "whoami user = $U (password $(printf %s "$P" | wc -c) chars)"
  echo "PING:            $(cli PING)"
  echo "INFO(server L1): $(cli INFO server | head -1 | tr -d "\r")"
  echo "CONFIG GET:      $(cli CONFIG GET maxmemory)"
  echo "KEYS *:          $(cli KEYS "*")"
  echo "GET foo:         $(cli GET foo)"
  echo "DEBUG SLEEP 0:   $(cli DEBUG SLEEP 0)"
  echo "FLUSHALL:        $(cli FLUSHALL)"
  echo "EVAL:            $(cli EVAL "return 1" 0)"
  echo "MODULE LIST:     $(cli MODULE LIST)"
  echo "ACL WHOAMI:      $(cli ACL WHOAMI)"
  echo "PSUBSCRIBE test: $(timeout 2 valkey-cli --tls --cacert /state/ca/ca.crt --sni valkey -h valkey -p 6379 --user "$U" PSUBSCRIBE "odc*" 2>&1 | head -3)"
  echo "PUBLISH odc:s4-test: $(cli PUBLISH odc:s4-test hello)"
  echo "PUBLISH evil:x:      $(cli PUBLISH evil:x hello)"
  echo "-- unauth (no password) PING --"
  valkey-cli --tls --cacert /state/ca/ca.crt --sni valkey -h valkey -p 6379 PING 2>&1
  echo "-- default user PING --"
  valkey-cli --tls --cacert /state/ca/ca.crt --sni valkey -h valkey -p 6379 --user default PING 2>&1
'
