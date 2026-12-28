# Stream S1 — the anonymous attacker from outside

Authorized security test of the owner's own system (the stack at `https://cabinet.test`, commit `578be226`).
Everything reachable **without a sign-in**. Author: S1. Status: in progress.

## Scope & method

Scope: the proxy and TLS (443/80), security headers on every answer kind, every anonymous address, enumeration and
guessing (sign-in throttle, activation, second-factor lockout as far as reachable anonymously), public verification by
code, CSRF/cross-origin, open redirects and path handling, and stranger-caused DoS.

Method: raw TLS/socket probes with `openssl`/`python3` inside WSL against the proxy on `127.0.0.1:443` (host
`cabinet.test`), and Node 24 (`run.sh`, host network, CA trusted) for app-level anonymous requests. The stack proxy is
reached via the published port `127.0.0.1:443:443`, so nginx sees the Docker gateway as the client address, **not**
loopback — relevant to the health-endpoint ACL. All scripts in `../scripts/s1/`. No secrets are printed (tokens/cookies
shown by presence only). I share the client address `127.0.0.1` with the other streams, so the cabinet's
address/`api`-minute buckets are shared; 429s from that cause are not findings.

## Coverage table

| # | Area / address | Verdict | Notes |
|---|---|---|---|
| 1 | TLS versions (1.0/1.1 refused, 1.2/1.3 only) | held | `scripts/s1/tls-versions.sh` |
| 1 | TLS ciphers (only the 6 configured; weak refused) | held | `tls-proxy.sh` §3 |
| 1 | Cert chain / SAN / validity / ALPN h2 / X25519 | held | test CA, depth 2, verify ok |
| 1 | SNI other-name & no-SNI → `ssl_reject_handshake` | held | unrecognized-name alert 112 |
| 1 | Session tickets off; cache on | held | tickets absent |
| 1 | Methods TRACE/CONNECT→405, PROPFIND/TRACK/odd→404/400, not reflected | held | `raw.py` |
| 1 | HTTP/1.0, HTTP/0.9, absolute-form | held | normalized; evil-absolute → 404 |
| 1 | Host: evil / dup Host / no Host / Host:port | held | 404 / 400 / 400 / 200(ignored) |
| 1 | X-Forwarded-For / -Proto / -Host / Forwarded spoof | held | overwritten/ignored by proxy & app |
| 1 | Header folding (obs-fold), oversized header/URL, many headers | held | 400 / 400 / 414 / 400 at nginx |
| 1 | Smuggling CL.TE / TE.CL / TE.TE / TE-space / dup-CL | held | all 400 at nginx |
| 1 | CL.0, pipelining | held | one clean response; proper pipelining |
| 1 | Proxy rate limit 50r/s burst 300 → 429 problem-JSON | held* | S1-05: 429 Content-Type wrong for asset paths |
| 1 | Body cap 51m → 413 (early) | held | nginx 413 before body read |
| 1 | Slowloris (3s drip) | held | survives <15s gaps by design; conn-limit caps count |
| 1 | Maintenance switch wiring (read only) | held | file-based 503; not created by S1 |
| 2 | CSP main / worker / pdf / push policies | held | match `SecurityHeadersMiddleware` |
| 2 | CSP-Report-Only (Trusted Types), Reporting-Endpoints | held | present on main policy |
| 2 | HSTS, nosniff, XFO DENY, Referrer-Policy, Permissions-Policy, COOP, CORP | held | on every answer kind |
| 2 | Cache-Control (no-store API, immutable assets, no-cache SPA) | held | correct |
| 2 | `Server` version hidden on cabinet vhost | held* | S1-01: leaks `nginx/1.30.9` on Host-mismatch/default server |
| 2 | COEP | info | absent (not required; no cross-origin isolation claimed) |
| 3 | Anonymous endpoint map (auth/context, sso/providers, maintenance, verify, unsubscribe, csp-reports, health, sign, media) | held | see findings; expected anonymous set only |
| 3 | `/internal/*` back-channel not exposed via proxy | held | GET→SPA shell, POST→404; real handler on separate listener |
| 3 | OpenAPI/scalar/swagger not exposed in prod | held | → SPA shell, `/openapi/v1.json`→404 |
| 3 | SCIM/MCP without token → 401 | held | `application/scim+json` / problem+json |
| 3 | `/media/{guid}` → 401; non-guid → SPA | held | no anonymous media |
| 3 | Malformed JSON / type / dup-keys / NUL / deep-nest / 2MB / array | held | 400/413/415, no stack trace |
| 4 | Sign-in: unknown / known-active / awaiting / blocked / bad-domain + wrong password | held | identical generic `validation` error |
| 4 | Sign-in timing (unknown vs known) | held | medians 132 vs 126 ms (dummy hash) |
| 4 | Sign-in throttle: 5 free then `sign_in_delayed` Retry-After 30 | held | `enum.mjs backoff` |
| 4 | Parallel race (20 simultaneous) | held | only 5 counted, 15 `sign_in_delayed` |
| 4 | Second-factor lockout anonymously | n/a | unreachable without a valid password |
| 4 | Activation start enumeration | held | identical 200 for every state; only awaiting account got mail |
| 4 | Activation /code: 5 wrong → ended; `/password` without code refused | held | `activation-code.mjs` |
| 4 | Can a stranger lock out / delay a victim | held | single source self-throttles; victim's known device/account never locked by password guesses |
| 5 | Public verification: wrong / unknown-org / garbage / case / path all identical 404 `no-store` | held | `verify-anon.mjs` |
| 5 | Verification code never reflected; proxy log redacts to `***` | held | confirmed in proxy log |
| 5 | Valid→200 / revoked→404 transition | not tested | no QES-signed demo doc to mint from (needs real key); held by code review + `DocumentVerificationTests` |
| 6 | Cookie attributes (af/lang/activation/passkey: `__Host-` Secure HttpOnly SameSite=Strict) | held | SSO (Lax) not observed (no provider configured) |
| 6 | CSRF: state-changing without token → 400 antiforgery; mismatched token → 400 | held | token bound to identity |
| 6 | Antiforgery-exempt (binding/renewal/unsubscribe/csp) need own secret | held | 401/400/204 |
| 7 | Open redirect / path traversal / `/o/` tricks / dir listing / SSO & unsubscribe redirects | held | fixed local targets; no traversal/leak |
| 8 | Proxy limiter 50r/s burst 300; body 51m; slowloris; conn limit | held | one short burst only |
| 8 | Stranger sharing client address throttles co-located users at the edge | residual | accepted ("stop a flood, not a busy office"); app api-bucket keyed by UserId isolates authenticated users |
| 8 | Witness (signed-in employee) usable in normal state | held | a.fedorenko context+documents ok |
| - | HTTP/2 downgrade smuggling (CRLF, TE, :authority mismatch) | held | h2 framing; TE ignored; mismatch → 421 |
| - | Port 80 redirect / default-server 444 | not tested | stack publishes 443 only |

## Confirmed findings

### S1-01 — nginx version disclosed on Host-mismatch / default-server responses (Low/Info)
- **Where:** `deploy/nginx/odc.conf` — the `listen 443 ssl default_server { ssl_reject_handshake on; }` block and the
  behaviour when a request over the `cabinet.test` TLS session carries a non-matching/absent `Host`. `server_tokens off`
  is set only inside the `cabinet.test` server blocks, not at `http{}` level nor on the default server.
- **Proof:** over TLS (SNI `cabinet.test`), `GET / HTTP/1.0` (no Host), `Host: evil.test`, and absolute-URI to
  `evil.test` all return nginx error pages carrying `Server: nginx/1.30.9` (and `<center>nginx/1.30.9</center>`), whereas
  requests with `Host: cabinet.test` return `Server: nginx` only. `scripts/s1/raw.py host_evil,http10,absform`.
- **Impact:** exact patch version disclosed to an anonymous client; eases targeting of version-specific nginx CVEs. Low
  because the image tag is otherwise pinned/knowable and the responses carry no app data.
- **Fix:** set `server_tokens off;` in the `http{}` block of `nginx.conf` (covers the default server too), or add it to
  the `ssl_reject_handshake` default server. A test could assert no response carries a version in `Server`.
- **Accepted residual?** Not recorded.

### S1-05 — proxy 429 problem-JSON served with the asset's Content-Type (Info)
- **Where:** `deploy/nginx/odc.conf`, `location @odc_too_many_requests` — sets `default_type application/problem+json`
  but, unlike `@odc_maintenance_problem`, does not clear the type with `types { }`.
- **Proof:** a rate-limit burst on `/favicon.svg` returns `429` with body `{"code":"too_many_requests",...}` but
  `Content-Type: image/svg+xml` (the extension-derived type wins over `default_type`). `scripts/s1/limits.py burst`.
- **Impact:** cosmetic/standards: the problem document is mislabelled for asset URLs; `X-Content-Type-Options: nosniff`
  is present so no rendering/XSS risk. Clients keying on content-type for the 429 body could misparse.
- **Fix:** add `types { }` (and an explicit `default_type application/problem+json`) to `@odc_too_many_requests`, as the
  maintenance location already does. Hold it with `ContainerSamplesTests`.
- **Accepted residual?** Not recorded.

## Notes / held-with-detail (not findings)

- **Health endpoints** `/health/live`, `/health/ready` → **403** through the published port: nginx `allow 127.0.0.1;
  allow ::1; deny all;` sees the Docker gateway as the client, so they are not anonymously reachable from the edge. On
  the host a probe must hit `127.0.0.1:5000` directly (as DEPLOYMENT.md says). Good.
- **FormerPage `/app/*`**: `//evil`, `/\evil`, `%5c`, `%0a` all redirect to `/`; `/app/%2f%2fevil` redirects to the
  **re-encoded same-origin** `Location: /%2f%2fevil.example` (browsers do not treat `/%2f%2f` as protocol-relative), so
  no open redirect. `scripts/s1/anon-sweep.mjs paths`.
- **Extensionless unknown paths** (`/.git/config`, `/App_Data/`, `/assets/`, `/o/ORG/../…`) return the SPA shell
  (`index.html`, 200) by the `{*path:nonfile}` fallback — no file content, no directory listing, no config/log leak.
- **`GET /api/v1/maintenance`** is anonymous by design (banner); reveals only phase/window/server-time/`canManage:false`.
- **`/api/v1/auth/sso/providers`** anonymous → `[]`; `/api/v1/sign-in-providers` (admin) → 401. Correct split.
- **X-Forwarded-*/Forwarded** from the client are overwritten (`X-Forwarded-For $remote_addr`, `X-Forwarded-Proto
  $scheme`) or ignored (RFC 7239 `Forwarded` unused by ASP.NET ForwardedHeaders); the app never reflected
  `X-Forwarded-Host`. Rate-limit key therefore cannot be moved by a spoofed header. (Confirmed by code + behaviour.)

- **Enumeration (item 4) — held thoroughly.** A wrong password for an unknown address, a known active account
  (`a.fedorenko`), an account awaiting activation (`h.didenko`), a blocked account (`h.romanenko`) and a malformed
  domain all return the **identical** `400 {code:"validation"}` generic error; timing medians are equal (132 vs 126 ms)
  because the handler hashes a dummy password for unknown accounts (`SignInHandler.CheckAsync`). The source throttle
  gives 5 free failures then `429 sign_in_delayed` with `Retry-After: 30` (doubling), and under a 20-way parallel race
  on one address only 5 attempts were counted (the rest `sign_in_delayed`) — the reservation-before-hash is atomic
  (`throttle.TryReserve` → `guards.ReserveAsync`). `scripts/s1/enum.mjs`.
- **A stranger cannot lock out a victim by password guessing.** `PasswordSignInAsync` is called with
  `lockoutOnFailure:false`, so wrong sign-in passwords never feed Identity's account lockout; they only feed the
  per-(address+source) throttle and the address's new-device guard. A single source self-throttles (5 fast, then
  exponential backoff), so reaching the 30-failures/hour new-device lock from one source takes about an hour, and even
  then the owner's **known device** keeps working (OWASP device-cookie design; `KnownDevices`). Multi-source lock of
  new-device sign-in for 15 min is the documented accepted residual; it could not be simulated (all streams share
  `127.0.0.1`). The second-factor lockout is unreachable anonymously (it needs a valid password first).
- **Activation (item 4) — held.** `POST /api/v1/auth/activation` for an unknown, active, blocked and
  awaiting-activation address all return an identical `200 {stage:"Code",resendAfterSeconds:60}` and set the activation
  cookie; only the genuine awaiting account (`h.didenko`) actually received an e-mail (verified in `/data/mail`, Subject
  "Код активації", recipient masked). `/code` for an unknown-address session decrements "remaining attempts" 4→0 then
  ends the challenge (`activation_expired`) after 5 wrong — the same path as a real account, so no enumeration;
  `/password` without a verified code is refused. `scripts/s1/activation.mjs`, `activation-code.mjs`.
- **Verification (item 5) — held on the anonymous side.** Every wrong/unknown-org/garbage/case/encoded/`/o/`-prefixed
  code returns an identical `404 verification_not_found` with `Cache-Control: no-store`, `application/problem+json`, and
  the code is **not** reflected in the body; the proxy access log redacts the code to `***` (`/verify/*` and
  `/api/v1/verification/*`, with the query dropped). The valid→200 / revoked→404 transition could not be exercised
  because no demo document carries a real QES signature (minting returns `409 verification_unsigned`); it is covered by
  code review (`VerifyDocumentQuery` looks up by SHA-256; a revoked/removed row → the same 404) and
  `DocumentVerificationTests`. `scripts/s1/verify-anon.mjs`.
- **Cookies & CSRF (item 6) — held.** Every visitor cookie is `__Host-`-prefixed, `Secure`, `HttpOnly`,
  `SameSite=Strict`, `Path=/`: `af` (session), `lang` (1 y), `activation` (30 m), `passkey` (5 m). State-changing
  requests without `X-CSRF-TOKEN` → `400 antiforgery`; a token from another session → `400 antiforgery`. The
  antiforgery-exempt endpoints each require their own secret: unsubscribe → `400 unsubscribe_invalid`, session
  binding/renewal → `401`, `/csp-reports` → `204` (anonymous by design, 64 KB cap). A valid token with a foreign
  `Origin` still processes (ASP.NET antiforgery is token-based, not Origin-based) — not exploitable because a cross-site
  page cannot read the token nor send the `SameSite=Strict` cookie. The SSO cookie (documented `SameSite=Lax`) was not
  observed live (no SSO provider configured). `scripts/s1/cookies-csrf.mjs`.
- **DoS (item 8).** The proxy limiter (50 r/s, burst 300) returns the problem-JSON 429 with `Retry-After` (one short
  380-request burst: 310×200, 70×429); the 51 MB body cap rejects early with 413; a 3 s-interval slowloris survives (by
  design, `client_header_timeout` counts the gap between reads) and `limit_conn 300` caps connection count. A signed-in
  witness (`a.fedorenko`) works normally. A stranger sharing the client address can exhaust the edge limiter for
  co-located users — accepted design; at the app layer the `api`-minute bucket is keyed by `UserId` for authenticated
  users (`GeneralRateLimits.ByMinuteOf`), so an anonymous flood does not consume a signed-in person's bucket. No
  minutes-long flood was run (shared address with other streams).

## Unproven suspicions

- **CL.0 cross-connection poisoning** could not be positively disproven from a single client stream (nginx↔Kestrel
  pooled connection). Observed: nginx read the CL body and returned exactly one clean `200` with keep-alive, which is
  consistent with Kestrel consuming the body (no desync). Not reproduced as an attack.
- **Multi-source new-device lock** of a victim (30 failures/hour from unknown devices) could not be simulated because
  all streams share `127.0.0.1`. It is the documented accepted residual (owner's known device keeps working).

## State left in the stack by S1

- Created **no** accounts; wrote **no** rows (the verification-code mint failed with `verification_unsigned`, so nothing
  was created and the revoke never ran).
- Consumed **1 of 2** allowed activation codes: one `.eml` to `h.didenko@odc.local` (its activation was not completed).
- Sent a few wrong-password sign-in attempts (≤6 each) to throwaway unknown addresses and to `a.fedorenko` /
  `a.iurchenko`; these only tripped the per-address/source **backoff** (resets within minutes) — no account lockout
  (`lockoutOnFailure:false`), no 2FA codes burned.
- Triggered the proxy's 429 once (~70 refusals in a 0.2 s burst on the shared address; recovers in ~1–2 s).
- Pulled the public `alpine:latest` image locally to read the mail volume read-only; started no long-running container.
- Signed in as `b.karpenko` and `a.fedorenko` (read-only requests only); no changes to any account.
