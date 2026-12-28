# S1 (anonymous outside) probes

All read-only / request-only. No secrets inside. Targets the stack proxy at `https://cabinet.test` (127.0.0.1:443).

Run raw TLS/HTTP probes directly in WSL:
```
wsl -d Ubuntu-24.04 -u root -- bash   <dir>/tls-proxy.sh
wsl -d Ubuntu-24.04 -u root -- bash   <dir>/tls-versions.sh
wsl -d Ubuntu-24.04 -u root -- python3 -I <dir>/raw.py [case|all]
wsl -d Ubuntu-24.04 -u root -- python3 -I <dir>/limits.py [burst N|body413|slowloris|all]
wsl -d Ubuntu-24.04 -u root -- bash   <dir>/h2-misc.sh
wsl -d Ubuntu-24.04 -u root -- bash   <dir>/mail.sh
```
Run Node app-level probes through the stack runner (`run.sh STATE SCRIPT`):
```
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/anon-sweep.mjs [headers|endpoints|malformed|paths|all]
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/reprobe.mjs
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/enum.mjs [identity|timing|backoff|race|all]
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/activation.mjs          # spends 1 activation code (h.didenko)
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/activation-code.mjs     # 0 codes (unknown addresses)
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/verify.mjs             # tries to mint a code as b.karpenko
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/verify-anon.mjs
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/cookies-csrf.mjs
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/sso-witness.mjs
bash pentest/tools/run.sh /root/pen-state/s1 <dir>/mailpeek.mjs [N]        # read-only, addresses masked
```

| file | scope item | what it does |
|---|---|---|
| tls-proxy.sh, tls-versions.sh | 1 | TLS versions, ciphers, cert, SNI reject, resumption |
| raw.py | 1 | methods, Host/XFF/Forwarded, folding, oversize, smuggling, pipelining |
| limits.py | 1,8 | rate-limit burst (429 shape), 413 body cap, slowloris |
| h2-misc.sh | 1 | HTTP/2 downgrade, :authority mismatch, OPTIONS *, port-80 |
| anon-sweep.mjs | 2,3,7 | headers per answer kind, anonymous endpoint map, malformed input, path/redirect tricks |
| reprobe.mjs | 3 | re-probe endpoints that hit the shared 429, paced |
| enum.mjs | 4 | sign-in enumeration (identity/timing), backoff, parallel race |
| activation.mjs, activation-code.mjs | 4 | activation start enumeration & /code limits |
| verify.mjs, verify-anon.mjs | 5 | verification code mint attempt + anonymous page attack |
| cookies-csrf.mjs | 6 | cookie attributes, CSRF, cross-origin, exempt endpoints |
| sso-witness.mjs | 7,8 | SSO/unsubscribe redirect targets + signed-in witness |
| mail.sh, mailpeek.mjs | 4 | read-only mail inspection (addresses masked, codes never printed) |
