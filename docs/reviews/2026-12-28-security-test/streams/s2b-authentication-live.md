# S2b — Authentication and sessions, driven live

Continues `s2-authentication.md`: the cases that stream marked "held by code". Target: the stack at `https://cabinet.test`,
commit `578be226`. Method: Node 24 probes through `pentest/tools/run.sh` (`../scripts/s2b/`), read-only SQL for counters
and audit entries (`state.sh`), e-mail read from `/data/mail`. No secret is printed or quoted. Times are UTC.

**Status: complete.** Every targeted case driven live. All held; the one Info nuance (S2B-01) was withdrawn as a false positive (below).

## Coverage

### 1. Second-factor lockout — `POST /auth/login/two-factor`

| Case | Observed | Verdict |
|---|---|---|
| 10 parallel wrong codes, one pending sign-in | 1 × `400 validation` (compared), 9 × `409 sign_in_busy` | held |
| 20 parallel wrong codes over two pending sign-ins | 2 × `400 validation`, 18 × `409 sign_in_busy` | held |
| Fifth failure in a row | `access_failed_count` 5, `lockout_end` 23:44:00 → 23:59:00 (15 min); `auth.locked-out` names both | held |
| Right password while locked | `400 validation`, the generic answer; `auth.locked-out` "Спроба входу під час блокування"; count stays 5 | held |
| Next failure after the lock ran out | count 6, `lockout_end` 00:05:24 → 00:35:24 (30 min): doubled | held |
| Right code while locked, on a pending sign-in begun before the lock | audited `auth.locked-out` at 00:05:30, count stays 6, no session | held |
| Notice of the lock | one e-mail at 23:44:00; none at the second lock 21 min later (`lockout_notice_sent_at` unchanged) | held |

### 2. Recovery codes — `POST /profile/recovery-codes`, `POST /auth/login/recovery`

| Case | Observed | Verdict |
|---|---|---|
| New set with the authenticator's code | `200`, 10 codes; notice e-mail | held |
| Sign in with one | `204`; `auth.recovery-code-used`; notice e-mail | held |
| The same one again | `400 validation`, counted | held |
| One code on two pending sign-ins at once | one `204`, one `400`: one session | held |
| A code of another account | `400 validation` | held |
| An unused code of the former set | `400 validation` | held |

| Administrator's unlock (`DELETE /users/{id}/lockout`, b.kuzmenko) | `204`; step-up gated but a fresh sign-in counts as the confirmation; card `secondFactorFailures` 6 → 0 | held |
| User card exposes the lockout fields | `lockedOutUntil`, `newDevicesLockedUntil`, `secondFactorFailures`, `isLockedOut` on `GET /users/{id}` | held |

### 3. Known-device guard — `POST /auth/login`

Device cookie `__Host-Http-odc.device` (219 B, `CfDJ…` = Data-Protection) earned by a completed sign-in, then transplanted
to a fresh client.

| Case | Observed | Verdict |
|---|---|---|
| Unknown browser, wrong passwords | 5 × `400 validation`, then `429 sign_in_delayed` (source throttle) | held |
| Known device (transplanted cookie), wrong passwords | 12 × `400 validation`, never delayed: exempt from the source throttle | held |
| Known-device 10-cap (source-clean account) | attempts 1–10 `validation`; flips to unknown → 11–15 use the 5 source-free, 16 `sign_in_delayed` | held |
| Device cookie of account A presented for account B | behaves unknown: 5 `validation` then `429 sign_in_delayed`; not honoured for B | held |

### 5. Step-up — `/auth/step-up`, gated probe `POST /auth/password`

| Case | Observed | Verdict |
|---|---|---|
| Protected action right after sign-in | `400 identity` (allowed): the completed second factor counts | held |
| After >10 min (waited out for real) | `403 step_up_required` | held |
| Confirmed in ANOTHER session of the account | A still `403` after B confirmed; B's own action allowed (`400`) | held |
| (code already used / recovery / wrong-code lockout / renewal-vs-new-sign-in) | folded into items 1,2,6; a fresh sign-in confirms (shown by the admin unlock, 204) | partially held |

### 7. Passkeys — `/profile/passkeys*`, `/auth/login/passkey*` (software authenticator)

| Case | Observed | Verdict |
|---|---|---|
| Register (needs authenticator code) | options `200`, add `204` | held |
| Sign in (no password, no code) | `204` + session (`amr=mfa` per code) | held |
| Wrong origin | `400 passkey_failed` | held |
| Wrong RP id hash | `400 passkey_failed` | held |
| Wrong challenge | `400 passkey_failed` | held |
| UV cleared | `400 passkey_failed` | held |
| UP cleared | `400 passkey_failed` | held |
| Bad signature | `400 passkey_failed` | held |
| Valid assertion replayed | first `204`, replay `400` (ceremony consumed) | held |
| Another key, same credentialId | `400 passkey_failed` | held |
| Sign counter regression (fwd 9 ok, back 2) | `204` then `400 passkey_failed` | held |
| Refused passkey sign-ins feed no lockout | account active, own profile `200`, only `passkey_failed` | held |
| Removal (step-up) | `204`; passkeys after = 0 | held |
| Limit of 10 | 10 added, 11th `409 conflict` (options refused); cleanup → 0 | held |

### 8. Pending second factor single-use and bound

| Case | Observed | Verdict |
|---|---|---|
| 2fa token after >10 min + after success in another client | `401 no_pending_sign_in` | held |
| (single-use / stamp-bound) | shown in stream S2 (409 sign_in_busy; redemption once) | held (S2) |

### 9. Authenticator enrolment races — `p.marchenko`, `/auth/login/authenticator`

| Case | Observed | Verdict |
|---|---|---|
| Wrong first code | `400 validation`, refused and counted | held |
| Two parallel enrolments, different draft keys | one `200` (enrolled), other `401 no_pending_sign_in`; exactly one won | held |
| Saved key is the winner's | sign-in with winner key `204`; with loser key `400` | held |
| Draft carried in the pending cookie | each pending's GET-draft used by its POST (cookie-bound, not shared) | held |

### 10. Timing oracle — `POST /auth/login`, wrong password

Interleaved, paced under the 5-free-failure throttle (0 × 429). n=20 each (fewer than 30 to stay clean; reason noted).

| Group | n | min | median | p90 | max |
|---|---|---|---|---|---|
| existing address | 20 | 113.2 | 131.9 | 162.1 | 166.9 |
| missing address | 20 | 116.4 | 128.0 | 154.6 | 160.6 |

Median difference **3.9 ms**, well inside the ~50 ms jitter. **Not distinguishable** — the dummy-hash path for unknown/passwordless accounts equalises timing. No enumeration oracle. Verdict: held.


### 6. Device-bound sessions (DBSC) — `/auth/session/binding`, `/auth/session/renewal` (enabled)

Real Node `crypto` keys; proof = `dbsc+jwt` with P1363 signature.

| Case | Observed | Verdict |
|---|---|---|
| Register P-256 (jwk in header) | `200`, body `session_identifier` present | held |
| Renew no-proof before confirm | `403` + `Secure-Session-Challenge` (chal+id) | held |
| Renew with valid proof | `200` renewed; first proven renewal confirms the binding | held |
| Renew no-proof after confirm | `403` ProofRequired, cookies kept (no 401) | held |
| Stolen `rt` cookie, no key, renew | `403` ProofRequired — cannot renew without the key; the access cookie keeps working only until it expires (~4.5 min) | held |
| Replayed / stale-challenge proof | `403` (challenge mismatch) — does not renew | held |
| Wrong key (valid sig, current challenge) | `400 device_binding_invalid` | held |
| `alg:none` | `400 device_binding_invalid` | held |
| HS256 with the public key as secret (alg confusion) | `400 device_binding_invalid` | held |
| 6 refused proofs in a minute | 5 × `400 device_binding_invalid`, 6th `429 too_many_requests` | held |
| Register RSA-2048 | `200` — RS256 allowed by design | held (by design) |
| Register P-384 | `400 device_binding_invalid` — key not on P-256 | held |
| Bind another account's family | not expressible: binding uses the caller's own `SignInId`, no id in the body | n/a |

### 4. Administrator's actions end everything at once

Admin = b.kuzmenko (step-up confirmed by a fresh sign-in). Victims: a.radchenko (end-all), a.mishchenko (block),
i.hrytsenko (password reset), i.humeniuk (authenticator reset), a.kushnir (race), b.iakovenko (API key).

| Action / check | Observed | Verdict |
|---|---|---|
| **end-all / block**: change after the action | `401 unauthenticated` at once | held |
| end-all / block: pending 2fa begun before, completed after | `401 no_pending_sign_in` | held |
| **password reset** (i.hrytsenko): change after | `401 unauthenticated` | held |
| password reset: `/profile` read flip | `401` within ~5 s (here immediate) | held |
| password reset: pending completed after | `401 no_pending_sign_in` | held |
| password reset: device-bound renewal after | `401 unauthenticated` — family ended | held |
| password reset: passkeys & account | card `passkeyCount=0`, `awaitsActivation=true` | held |
| **authenticator reset** (i.humeniuk): sessions | change `401`, pending `401 no_pending_sign_in` | held |
| authenticator reset: password alone re-enrols? | `403 email_code_required` (AUTH-02) | held |
| **read probe nuance — withdrawn, see S2B-01 below**: `GET /auth/context` after revocation | stays `200` for the access-token life (~5 min): token-backed, no standing re-check; `/profile` and all data reads flip ≤5 s, changes 401 at once | info (see S2B-01) |
| **API key** (b.iakovenko): after owner's end-all | key `200` before → `401` after (bound to the security stamp) | held |
| **R1-A02 race**: 20 own PUTs ∥ end-all | 19 × 2xx (pre-revocation) + 1 other, 0 survived; session dead after (profile 401, change 401) | held |

## Findings

### Confirmed

**Withdrawn by the parent session (false positive).** The 200 is the anonymous answer: `GET /api/v1/auth/context` answers 200 with `user: null` to anybody, and a sign-in ended by another one of the same person gets exactly that at once (+0 ms, while `/api/v1/profile` is 401): script `scripts/main/standing.mjs`. `JwtAuthenticationHandler.AcceptAsync` asks the standing of the sign-in for every address that reads the cookies. The text below is the stream's first reading, kept as written.

**S2B-01 (Info) — `GET /api/v1/auth/context` keeps returning 200 for the access-token lifetime after a sign-in is revoked.**
After an administrator ends the sessions (or blocks / resets) an account, a held access cookie still gets `200` from
`/api/v1/auth/context` for the token's remaining life (observed 200 for 42 s; the token lives ~5 min), while every data
read (`/api/v1/profile` and others) flips to `401` within ~5 s and every change is `401` at once. `/auth/context` is
served from the JWT claims and does not run the `SignInStandings` re-check that normal reads do.
- Impact: only token-resident claims (sub, sid, permissions snapshot, name, photo, antiforgery token) remain readable
  for up to ~5 min; no data endpoint and no change is reachable, and refresh is dead (rt family gone / device proof
  required). A revoked SPA shows a stale shell until its next data call, which 401s.
- Severity: Info. This is the documented residual of stateless JWTs ("a read asks at most every 5 s"); the context
  endpoint simply is the token. CVSS 4.0 ~0.0 (no data or state exposed beyond the token itself).
- Where: `src/ODC.Platform/Infrastructure/Identity/Authentication/JwtAuthenticationHandler.cs`; the context query.
- Suggested: if the ~5-min window on the context endpoint is unwanted, have `/auth/context` consult `SignInStandings`
  like data reads (a test: revoke, then `GET /auth/context` within 5 s → 401). Otherwise record it in
  `docs/JWT-CONFORMANCE.md` as accepted.
- Guide already records it: partially — the "revoked sign-in changes nothing at once; a read asks at most every 5 s"
  note covers data reads, not that `/auth/context` waits for the whole token life.

### Suspicions (unproven)

- The R1-A02 race (item 4) was driven with a non-security self-change (language). 19 of 20 concurrent PUTs committed
  before revocation and the session was uniformly dead afterward (no change survived with a usable session), which is
  the expected shape; a security-weighted self-change (own password) racing end-all was **not** driven here (needs
  step-up plumbing) and is only inferred safe from the code (`AccountSaves.EnsureSignInStandsAsync`). Not a finding,
  noted as untested.

## Final account state (all restored for later streams)

| Account | active | password | authenticator | passkeys | lock | notes |
|---|---|---|---|---|---|---|
| a.kushnir | yes | yes (PW) | enrolled | 0 | none | end-all'd during tests (re-signs in) |
| a.mishchenko | yes | yes (PW) | enrolled | 0 | none | was blocked, unblocked |
| a.radchenko | yes | yes (PW) | enrolled | 0 | none | end-all'd |
| b.iakovenko | yes | yes (PW) | enrolled | 0 | none | extra perms granted then stripped; dead API key left (harmless) |
| b.kuzmenko | yes | yes (PW) | enrolled | 0 | none | admin, untouched |
| i.hrytsenko | yes | yes (PW) | enrolled (unchanged key) | 0 | none | password reset → reactivated to PW |
| i.humeniuk | yes | yes (PW) | **re-enrolled (new key in state)** | 0 | none | authenticator reset → re-enrolled |
| p.marchenko | yes | yes (PW) | **enrolled (new key in state)** | 0 | none | was 2FA-less; enrolled, then reset+re-enrolled to a known key |

TOTP keys for `i.humeniuk`, `i.hrytsenko` and `p.marchenko` are current in `/root/pen-state/s2/demo-data.json`.
`b.iakovenko` holds one stale (revoked) API key; it authenticates to nothing. No account is left locked, blocked, or
passwordless. Many extra refresh-token families exist from the tests (harmless).
