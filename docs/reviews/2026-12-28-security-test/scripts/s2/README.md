# S2 — authentication, sessions, tokens: probe scripts

Node 24 scripts run beside the live stack through the test harness:

```
# once per machine:
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash -lc 'mkdir -p /root/pen-state/s2 && cp -n /root/pen-state/demo-data.json /root/pen-state/s2/'
# run a probe (REPO = /mnt/c/Users/USER/Documents/kod-education-platform):
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash "$REPO/pentest/tools/run.sh" /root/pen-state/s2 "$REPO/docs/reviews/2026-12-28-security-test/scripts/s2/<script>.mjs"
```

The harness mounts `/tool` (the DemoData library — `World`, `Browser`, `totp`), `/state` (a copy of the demo
accounts' state, including enrolled authenticator keys), `/data` (the cabinet data volume read-only, mail at
`/data/mail`), `/out` (writable). The demo password comes from a root-only env file; **no script prints a secret** —
cookies, tokens, codes and passwords are shown as lengths/first-chars or not at all.

| # | script | scope point | what it checks |
|---|--------|-------------|----------------|
| 00 | `00-recon.mjs` | 3, 8 | cookie names/attributes/prefixes, anonymous answers of auth endpoints, `no-store` |
| 01 | `01-cookies.mjs` | 3 | tamper/truncate/wrong-purpose access cookie, cross-account cookie & antiforgery swap, replay after sign-out |
| 02 | `02-refresh.mjs` | 3 | refresh rotation, reuse of an old generation revokes the family, 10s prev-gen window, parallel refresh no fork |
| 03 | `03-2fa-race.mjs` | 2 | pending-2FA redemption race (one session), TOTP step single-use across two pending sign-ins |
| 04 | `04-password.mjs` | 1, 6 | generic sign-in errors, address normalization, odd/long/empty passwords, weak/breached rejection on change |
| 05 | `05-sessions.mjs` | 3, 6 | password change ends others/keeps this (restores pw), sessions list & end another, current/unknown guards |
| 05b | `05b-read-window.mjs` | 3 | sign-out-everywhere; revoked changing request refused at once vs. read window |
| 06 | `06-email-change.mjs` | 6 | e-mail change needs authenticator code (reject only), non-address change needs none, proven-address 409 |
| 07 | `07-stepup.mjs` | 2 | step-up granted by sign-in completion, code single-use across step-up and sign-in |
| 08 | `08-signout-headers.mjs` | 8 | `Clear-Site-Data` on logout & ended 401 (not cookies), stranger 401, `no-store` |
| 08b | `08b-backchannel.sh` | 7 | `auth:8444/internal/v1/renewals` mTLS handshake with no client cert (from the stack network) |
| 09 | `09-activation.mjs` | 4 | legitimate activation of `p.marchenko`, then no-request / wrong-browser / race attacks (reads code from `/data/mail`) |
| 10 | `10-renewal-limiter.mjs` | 3 | refresh-rotation limiter: 30/min then 429, family intact |
| 11 | `11-passkey-dbsc.mjs` | 5, 3 | passkey options/assertion rejection, step-up gate; DBSC registration offer + forged binding/renewal rejection |

The `web`/`auth` container inspection (no private signing key on `web`, key present on `auth`, public back-channel 404)
was done with ad-hoc `docker exec`/`docker run` read-only commands recorded in the report, not a committed script.

Accounts: stream employees `a.kushnir`, `a.mishchenko`, `a.radchenko`, `b.iakovenko`, `i.hrytsenko`, `i.humeniuk`
(ORG); platform admin `b.kuzmenko`; `p.marchenko` (awaits activation); `h.romanenko` (blocked). `sysadmin@odc.local`
and the owner account are never touched.
