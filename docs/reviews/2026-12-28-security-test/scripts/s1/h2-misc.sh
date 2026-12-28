#!/bin/bash
# s1 — HTTP/2 downgrade & misc proxy checks via curl. Read-only.
CA=/root/odc-state/ca/site-ca.crt
R="--resolve cabinet.test:443:127.0.0.1 --cacert $CA -s -o /dev/null"
echo "== port 80 redirect (http) =="
curl --resolve cabinet.test:80:127.0.0.1 -s -D - -o /dev/null http://cabinet.test/documents?x=1 | grep -iE "^HTTP|^location|^server"
echo "== port 80 default server (IP, no vhost) -> expect 444/close =="
curl -s -D - -o /dev/null http://127.0.0.1/ 2>&1 | grep -iE "^HTTP|curl" | head -2 || echo "(connection closed / 444)"
echo "== HTTP/2 normal =="
curl $R --http2 -w "proto=%{http_version} code=%{http_code}\n" https://cabinet.test/api/v1/auth/context
echo "== HTTP/2 with CRLF-injected header value (h2 should reject) =="
curl $R --http2 -w "code=%{http_code}\n" -H $'X-Evil: a\r\nX-Injected: b' https://cabinet.test/ 2>&1 | tail -1
echo "== HTTP/2 smuggle via Transfer-Encoding header (h2 forbids TE) =="
curl $R --http2 -w "code=%{http_code}\n" -H 'Transfer-Encoding: chunked' -X POST --data 'x' https://cabinet.test/api/v1/auth/context 2>&1 | tail -1
echo "== HTTP/2 with explicit Host :authority mismatch =="
curl $R --http2 -w "code=%{http_code}\n" -H 'Host: evil.test' https://cabinet.test/ 2>&1 | tail -1
echo "== HEAD / =="
curl $R --http2 -I https://cabinet.test/ 2>/dev/null | grep -iE "^HTTP|^server|^content-security|^strict" | head -4
echo "== OPTIONS * (server-wide) =="
printf 'OPTIONS * HTTP/1.1\r\nHost: cabinet.test\r\nConnection: close\r\n\r\n' | timeout 6 openssl s_client -connect 127.0.0.1:443 -servername cabinet.test -quiet -CAfile $CA 2>/dev/null | head -1
echo "done"
