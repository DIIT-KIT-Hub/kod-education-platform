# S2 — Authentication, sessions and tokens

Penetration test of the ODC/КОД cabinet (owner-requested, authorized). Stream S2 covers proving identity and staying
signed in: password sign-in, the second factor, tokens and cookies, activation, passkeys, changing one's own security
data, the web/auth process split, and sign-out. Companion sign-in services (OIDC, LDAP) are **not running** in this
stack and are reported by code review only.

- **Target:** the live Compose stack behind `https://cabinet.test` (proxy → `web`/`auth`/`worker`, PostgreSQL 19,
  RabbitMQ, Valkey, processing, clamd). Roles are split: `odc-stack-web-1` (`Hosting__Role=Web`),
  `odc-stack-auth-1` (`Auth`), `odc-stack-worker-1` (`Worker`).
- **Method:** Node 24 probes beside the stack through `pentest/tools/run.sh` (scripts in
  `../scripts/s2/`, index in its `README.md`), driving the real HTTP surface with the DemoData `World`/`Browser`
  harness; container inspection with `docker exec`/`docker run` (read-only); source read of every component in scope.
  No secret (password, code, cookie, token, key) is printed by any probe or quoted here.
- **Accounts used:** stream employees `a.kushnir`, `a.mishchenko`, `a.radchenko`, `b.iakovenko`, `i.hrytsenko`,
  `i.humeniuk` (ORG); `p.marchenko` (activated during the test — see "State left changed"); `h.romanenko` (blocked,
  read-only). The owner account and `sysadmin@odc.local` were never touched.
- **Verdict:** no confirmed authentication vulnerability. Every control in scope that could be exercised live held;
  the remainder is confirmed by source. The findings section records informational observations and the deviations the
  codebase already documents as accepted. Three items are suspicions that could not be proven live (crypto-level DBSC,
  passkey positive flow, timing) and are marked as such.

---

## Coverage

Legend: **held** = attack attempted live, defense stood; **held (code)** = verified by source read, not reproducible
live here (reason given); **n/t** = not tested (reason given).

### 1. Password sign-in

| Check | Address / component | Result |
|---|---|---|
| Generic error for unknown / blocked / awaiting-activation / wrong-password | `POST /api/v1/auth/login` | **held** — all four answer identically `400 validation` (probe 04) |
| Dummy hash so unknown accounts cost the same | `SignInHandler.cs:149–195` | **held (code)** — unknown/passwordless/wrong compute a full-cost `PasswordHasher.HashPassword`; live timing not cleanly measurable under the shared throttle (suspicion S2-S3) |
| Address normalization (case, whitespace, IDN) | `EmailLookupNormalizer`, login | **held** — `UPPERCASE`, mixed-case + leading/trailing spaces sign in; trailing-dot domain rejected `400 validation` (probe 04) |
| Over-long / Unicode / empty password | login | **held** — 200-char, NFC, empty all answer generic `400 validation`, never 500 (probe 04) |
| Password lane (anonymous hash concurrency, 503) | `PasswordLane` | **held (code)** — bound to CPU count, 2 s wait → `server_busy`; not flooded live (shared limits) |
| Hash upgrade on sign-in | `CabinetUserManager.CheckPasswordAsync` | **held (code)** — conditional rehash, no new stamp; not observable over HTTP |
| Breached / common / short / long rejected on change | `POST /api/v1/auth/password` | **held** — `passwordpassword`, `aaaaaaaaaaaa`, `123456789012`, 11-char, 129-char all `400 identity`; nothing committed (probe 04) |

### 2. Second factor

| Check | Address / component | Result |
|---|---|---|
| Pending `2fa+jwt` single-use + atomic hold (redemption race) | `POST /api/v1/auth/login/two-factor` | **held** — 10 parallel completions with the right code → **exactly one** session (`204`), nine `sign_in_busy` (probe 03) |
| TOTP step single-use across two pending sign-ins | login/two-factor | **held** — first `204`, second (same step) `400 validation` (probe 03) |
| TOTP code consumed by step-up cannot complete a sign-in | step-up → login/two-factor | **held** — same code after step-up → `400 validation` (probe 07) |
| Wrong-code lockout (reserve-before-compare, doubling, notice) | `AccountLockout` | **held (code)** — atomic UPDATE reservation, doubling in SQL; not driven to a lock live (would lock accounts still needed) |
| Recovery codes single-use / parallel redemption / format | `RecoveryCodeSet` | **held (code)** — salted-hash, redeemed via `AccountSaves` replay; no recovery codes available for these accounts live (n/t) |
| Step-up window 10 min, binding to this sign-in | `IStepUp`/`StepUp`, `RefreshTokenFamily.ConfirmedAt` | **held (code)** — `ConfirmedAt` is per-family; a just-completed sign-in satisfies step-up (confirmed live, probe 07). Cross-session binding and the 10-min expiry need a >10-min wait → **n/t live**, structurally guaranteed by the per-family column |
| Authenticator enrolment: draft key in cookie, stolen password can't replace key | `NewAuthenticator` | **held (code)** — draft in the pending-2FA cookie, saved only with the first right code |
| E-mailed code required after admin authenticator reset | `User.AuthenticatorResetAt` | **held (code)** — `email_code_required` until the e-mailed code; not driven live (would reset an account's authenticator) |

### 3. Tokens and cookies

| Check | Address / component | Result |
|---|---|---|
| Cookie prefixes/attributes | all | **held** — `__Host-Http-odc.{af,at,rt,device,2fa}` all `Secure; HttpOnly; SameSite=Strict; Path=/` (probe 00) |
| Tamper / truncate / wrong-purpose access cookie | any protected GET | **held** — all three → `401 unauthenticated`, anonymous (probe 01) |
| Cross-account cookie swap | `/api/v1/profile/sessions` | **held** — B's own token authenticates as B; no confusion (probe 01) |
| Antiforgery bound to the subject | `PUT /api/v1/auth/session/activity` | **held** — A's CSRF token on B's session → `400 antiforgery`; B's own → `204` (probe 01) |
| Replay captured cookies after sign-out | protected GET | **held** — `at`+`rt` or `rt`-only after logout → `401` (probe 01) |
| JWT forgery / alg confusion / `kid` tricks | `JwtCompactForm`, `JwtTokenService` | **held (code)** — access token is DP-encrypted in the cookie, never exposed as plaintext (confirmed: no JWT recoverable client-side); bearer `Authorization` is not read by the JWT scheme; strict compact form, exact `kid` resolver, per-key algorithm |
| Refresh rotation; reuse of an old generation revokes family | `/api/v1/profile/sessions` (rt) | **held** — ≥2-generation-old token → `401`, family revoked; once-current token after revoke → `401` (probe 02) |
| 10 s prev-generation reuse window | refresh | **held / documented** — prev-gen within 10 s returns the current token, no revoke (RFC 9700 accepted residual) |
| Parallel refresh forks no family | refresh | **held** — 8 parallel uses of one token → one rotation; the 8 distinct cookie values are DP ciphertexts of the same generation (probe 02) |
| Renewal limiter 30/min | refresh | **held** — exactly **30** rotations, 31st → `429 too_many_requests` `Retry-After: 59`, family intact (probe 10) |
| Session after password change (others end, this continues) | `POST /api/v1/auth/password` | **held** — other session `401`, current `200`; password restored (probe 05) |
| Sign-out-everywhere | `POST /api/v1/profile/sign-out-everywhere` | **held** — `204`, other sessions end, current survives (probe 05b) |
| Revoked session: changing request refused at once, read window | activity vs. sessions | **held** — changing request `401` immediately; read flipped to `401` in ~12 ms (documented ≤5 s cache) (probe 05b) |
| Sessions list + end another; current/unknown guards | `GET/DELETE /api/v1/profile/sessions{/id}` | **held** — list carries no secret; `DELETE` current → `400 current_session`, unknown id → `404`, other → `204` (probe 05) |
| Device cookie copy / 10-guess guard / 5-account cap | `KnownDevices`, `DeviceLimits` | **held (code)** — encrypted, per-account nonce, 10 wrong over nonce life then counts as unknown; never skips 2FA; not driven live (would spend ~10 wrong passwords) |
| DBSC registration offered on sign-in | login/two-factor response | **held** — `Secure-Session-Registration` present (probe 11) |
| DBSC binding / renewal reject forged proofs | `POST /api/v1/auth/session/{binding,renewal}` | **held** — garbage proof → `400 device_binding_invalid`; garbage renewal → `401` (probe 11) |
| DBSC crypto specifics (challenge single-use, P-256, proof replay, bind another's family) | `DeviceChallenges`, `DeviceKey.IsOnP256`, `RefreshTokenStore` | **held (code)** — one-time DP challenge naming family+generation, curve check, reuse detection; EC-level forgery **not tested live** (suspicion S2-S1) |
| Activity ping / absolute lifetime enforced | `PUT /api/v1/auth/session/activity`, `RefreshTokenFamily` | **held (code)** — idle end moves only on real activity; absolute 12 h / idle 1 h enforced in `RefreshAsync` (can't wait 12 h live) |
| `auth_time` never extended | `RefreshSignInAsync` | **held (code)** — `auth_time` preserved across refresh |
| SignalR closed on sign-in end | `LiveSignInCheckService` | **out of S2 scope depth** — noted; closure within 30 s by code |
| Session fixation / sign-in over existing session | login | **held (code)** — pre-auth cookies (`2fa`, activation) are fresh server-generated values; the refresh family is created fresh at completion |

### 4. Activation (`/api/v1/auth/activation`)

| Check | Result |
|---|---|
| Legitimate activation of `p.marchenko` end-to-end | **done** — start → code (from `/data/mail`) → verify → set password → sign-in reaches `Setup` (probe 09) |
| Browser with no request verifies/sets password | **held** — `POST /code` and `/password` → `404 no_activation` (probe 09) |
| Second browser sets password on the verified browser's request | **held** — `400 activation_expired` (nonce-bound) (probe 09) |
| Verify → set-password race (one activation, one entry) | **held** — 6 parallel set-password → **one** `200`, five `activation_expired`; single-entry corroborated by code (`AccountActivationService`, reviews R1-Y04/Z02) |
| No enumeration: start after activated matches a fresh start | **held** — identical `200` shape (probe 09) |
| Silent pause, long codes, per-network budget, other-browser budget | **held (code)** — `ActivationOptions`, `ActivationChallenge`; not driven to the pause/long-code ceiling live (shared mail budget; ≤1 code spent) |

### 5. Passkeys

| Check | Result |
|---|---|
| Usernameless login options (no enumeration) | **held** — `POST /login/passkey/options` (anon) → `200` + challenge (probe 11) |
| Invalid assertion rejected | **held** — malformed assertion → `400 validation`; a well-formed-but-invalid assertion → `passkey_failed` (code) (probe 11) |
| Adding a passkey needs step-up + authenticator code | **held (code)** — `profile/passkeys`; live empty body → `400 validation` (probe 11) |
| Challenge single-use, origin/RP binding, UV, sign counter, admin reset removes | **held (code)** — `PasskeyCeremonies` (one-time cookie), `PasskeySettings` (origin fixed by `Email:SiteUrl`), `IdentityService.RemovePasskeysAsync`; positive WebAuthn flow **not tested live** (needs a credential; `Clients/SoftwarePasskey` in integration tests) — suspicion S2-S2 |

### 6. Changing own security data

| Check | Address | Result |
|---|---|---|
| E-mail change needs the authenticator code | `PATCH /api/v1/profile` | **held** — new address with no code / wrong code → `403 forbidden`, address unchanged (probe 06) |
| Non-address profile change needs no code | `PATCH /api/v1/profile` | **held** — phone change `204` (probe 06) |
| Confirm-address code on an already-proven address | `POST /api/v1/profile/email/code` | **held** — `409 email_already_confirmed` (probe 06) |
| E-mail confirmation code guard (5 wrong → lock 1 h) | `/api/v1/profile/email/confirmation` | **held (code)** — `SignInGuardStore.EmailConfirmationKey`; not driven live (accounts' addresses already proven) |
| Password change: current password counted, others end, this kept | `POST /api/v1/auth/password` | **held** — see §3 (probe 05) |
| Admin actions don't outlive on victim (reset/block/unlock/end) | `IdentityService`, `AccountSaves` | **held (code)** — stamp change ends families; not driven live (would disrupt accounts) |

### 7. Process split (web / auth)

| Check | Result |
|---|---|
| `web` holds no private signing key | **held** — `web` `/etc/odc` has only `jwt-public-key.pem`; `jwt-signing-key.pem` absent; `Hosting__Role=Web`, only `Jwt__VerificationKeyPaths` set (container inspection) |
| `auth` holds the private key | **held** — `jwt-signing-key.pem` present on `auth`, `Hosting__Role=Auth`, `AllowedClients=odc-web` |
| Back channel requires mTLS | **held** — TLS handshake to `auth:8444/internal/v1/renewals` with no client cert: server sends `Request CERT`, connection cannot complete (`http=000` on every stack network) |
| Back channel not exposed publicly | **held** — `POST https://cabinet.test/internal/v1/renewals` → `404` |
| `web` cannot mint/extend a session without `auth` | **held (code)** — structurally (no signing key); `RemoteSignInRenewals` → `503 sign_in_unavailable` when `auth` is down (not stopped live — stack must stay up) |
| Sign-in address at the wrong role → 404 | **held (code)** — `AuthServerAddresses`, `EndpointPlacementTests`; routing is proxy-enforced, not forcible live |

### 8. Sign-out / shared computers

| Check | Result |
|---|---|
| `Clear-Site-Data` on sign-out (cache+storage, not cookies) | **held** — logout `204`, `Clear-Site-Data: "cache","storage"`, `at`/`rt`/`2fa` cleared, device + language kept (probe 08) |
| Ended-session 401 carries `Clear-Site-Data`; stranger 401 doesn't | **held** — ended → `"cache","storage"`; anonymous → none (probe 08) |
| `no-store` on `/api` answers | **held** — logout and both 401s carry `Cache-Control: no-store` (probe 08) |
| Back-button / SPA cache, sign-out when server unreachable | **held (code)** — `no-store` on API; client `logout()` clears local state regardless of the server answer |

### OIDC / LDAP — code review only; live test in a later pass

Companion services are not running. To attack live later, stand up an OIDC provider and an LDAP directory and test:
- **OIDC** (`Auth/Sso`): callback with a replayed/forged `state`/`nonce` (the one `SameSite=Lax` cookie
  `__Host-Http-odc.sso`, one-time via `TwoFactorRedemptions`); linking by `sub` vs. by `email_verified`; that no
  account is ever created; that a holder of `administration.all` is refused; that it replaces the password but **not**
  the second factor (callback opens the same pending 2FA); `?sso=…` redirect-only error surface.
- **LDAP** (`Auth/Ldap`): only `Authentication:Ldap:AllowedHosts`, always TLS; one search + exactly one bind with a
  decoy where the password must not go (no user enumeration); never an empty-password bind; no filter built from text;
  `administration.all` holders and unlinked-unproven accounts keep the cabinet's password; no fallback while the
  directory is down (`directory_unavailable`); stricter guessing limits so the directory never locks the person.

---

## Findings

No confirmed authentication vulnerability. Items below are informational or already-documented accepted deviations.

### S2-I1 — 10-second refresh-token reuse window (informational; documented, accepted)
- **Severity:** Informational. **CVSS 4.0:** n/a (design, within RFC 9700 guidance).
- **Where:** `RefreshTokenStore.RefreshAsync`; `RefreshTokenReuseInterval = 10 s`.
- **Observed:** a previous-generation token presented within 10 s returns the current token without rotation and
  without revoking the family (probe 02). A ≥2-generation-old token revokes the family at once.
- **Impact:** a captured refresh token can be used in parallel with the legitimate browser for up to 10 s without
  tripping reuse detection. Bounded, and the design choice for parallel requests.
- **Fix / status:** documented and accepted (CLAUDE.md "rotating refresh tokens"; RFC 9700 §4.14.2 allows a short
  grace). No change recommended.

### S2-I2 — up to ~5 s read-standing cache after revocation (informational; documented, accepted)
- **Severity:** Informational. **CVSS 4.0:** n/a.
- **Where:** `SignInStandings` (5 s), `JwtAuthenticationHandler.AcceptAsync`.
- **Observed:** a **changing** request on a revoked session is refused at once; a **read** may be served from the 5 s
  standing cache. Live, the read flipped to `401` in ~12 ms because no fresh standing was cached (probe 05b).
- **Impact:** at most ~5 s of continued read access after revocation; no state change possible in that window.
- **Fix / status:** documented and accepted (CLAUDE.md "a read asks the same at most every 5 s per server"). No change
  recommended.

### S2-I3 — access token valid up to its 5-minute lifetime after revocation for reads (informational; documented)
- **Severity:** Informational. **CVSS 4.0:** n/a.
- **Where:** stateless `at+jwt` (5 min); changing requests re-check family standing.
- **Observed/known:** by design a valid access cookie authenticates reads until it expires; changing requests
  (`AcceptAsync` fresh standing) and this stream's replay-after-sign-out test (probe 01) show state changes are blocked
  at once and a *deleted* family fails reads too.
- **Fix / status:** documented residual (JWT review 2026-12-23). No change recommended.

## Suspicions (not proven)

- **S2-S1 — DBSC cryptographic enforcement not exercised live.** Forged/garbage binding and renewal proofs are
  rejected (`device_binding_invalid`, `401`), and the code enforces one-time challenges bound to family+generation, a
  P-256 curve check and refresh reuse detection. The EC-signature-level attacks (valid proof replayed across
  generations, a proof signed by a P-256 key for another family, binding a family one does not own) were **not**
  reproduced with a real signing key. No weakness observed; unproven. Recommend a later pass with a software EC device
  (`SoftwareDevice`).
- **S2-S2 — passkey positive flow not exercised live.** Options and rejection paths hold; a genuine WebAuthn assertion
  (resident key, origin/RP, sign counter, challenge single-use) was not driven with a credential. No weakness observed;
  unproven. Recommend a later pass with `Clients/SoftwarePasskey`.
- **S2-S3 — sign-in timing oracle.** The dummy hash is full-cost in source, so unknown vs. known-wrong should be
  indistinguishable; a clean live measurement was not possible because the shared sign-in throttle (other streams on
  the same address) adds variable latency. No oracle observed; unproven.

## State left changed (for the coordinator)

- **`p.marchenko@odc.local` is now ACTIVATED** (password = the demo password; **2FA not yet enrolled**, next step
  `Setup`). This was the mandated one-time legitimate activation. Any stream relying on `p.marchenko` being in the
  *awaiting-activation* state must account for this.
- Authenticator keys for `a.kushnir`, `a.mishchenko`, `a.radchenko`, `b.iakovenko`, `i.hrytsenko`, `i.humeniuk` are in
  the S2 state file (`/root/pen-state/s2/demo-data.json`); these accounts already had 2FA.
- Non-zero but well-below-lock counters: `a.radchenko` ~2 wrong second-factor attempts, `a.mishchenko` 1, `a.kushnir` 1
  wrong sign-in password (throttle only). No account was locked. Several refresh-token families were created and
  revoked by the token tests; these end on their own.
- No repository file outside this stream's folder was changed; no stack container was stopped or reconfigured; all DB
  access was read-only.
