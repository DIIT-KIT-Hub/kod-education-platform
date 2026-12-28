# S2b scripts — authentication and sessions, driven live

Run each through the pentest harness (state `/root/pen-state/s2`, which holds `demo-data.json` with the accounts'
TOTP keys). From WSL:

    bash docs/reviews/2026-12-28-security-test/scripts/s2b/run.sh <script>.mjs

`lib.mjs` — shared helpers: `pending`/`signIn` (TOTP), `raw` (status/code/headers), `Device` (DBSC P-256/RSA proofs),
`Passkey` (WebAuthn software authenticator), `findMail`/`codeFromMail` (reads `/data/mail`, decodes RFC 2047 + QP).

| Script | Item | What it drives |
|---|---|---|
| `03-admin-unlock.mjs` | 1 | admin unlock + user-card lockout fields |
| `03b-known-device.mjs`, `03c-device-cap.mjs` | 3 | known-device guard, 10-cap, cross-account cookie |
| `04a-admin-core.mjs` | 4 | end-all / block: sessions die |
| `04b-admin-reset.mjs` | 4 | password reset (passkey+device removed), authenticator reset (email-code) |
| `04c-readflip.mjs` | 4 | how long a read survives revocation |
| `04d-race-apikey.mjs` | 4 | R1-A02 race; API key dies with the owner's sessions |
| `04e-restore.mjs`, `04f-fix-pmarchenko.mjs` | — | restore accounts; re-enrol known keys |
| `bg-longwait.mjs` | 5, 8 | step-up 10-min expiry (cross-session); pending-token 10-min expiry |
| `06-device-bound.mjs`, `06b-proof-429.mjs` | 6 | DBSC register/renew/forge; 5-refusals→429 |
| `07-passkeys.mjs`, `07b-passkey-limit.mjs` | 7 | passkey register/sign-in/attacks/removal; 10-limit |
| `09-enrolment-race.mjs` | 9 | parallel authenticator enrolment (p.marchenko) |
| `10-timing.mjs` | 10 | sign-in timing oracle (existing vs missing) |
| `state.sh <n> [addr]` | — | read-only account/guard/audit state |

No secret is printed; scripts read keys from state and show only lengths/first bytes.
