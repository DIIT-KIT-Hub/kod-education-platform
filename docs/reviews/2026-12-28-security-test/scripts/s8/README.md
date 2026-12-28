# S8 probe scripts — abuse of business logic, substitution, races

Node ESM scripts run inside the pentest harness container against the live stack
(`https://cabinet.test`). Each imports `s8lib.mjs`, which wraps the seeding tool's
`World`/`Browser` client (`/root/odc/tools/DemoData/lib/`, mounted read-only at `/tool`).

Run one with the harness runner (reads secrets from files; never prints them):

```
wsl -d Ubuntu-24.04 -u root -- bash <pentest>/tools/run.sh /root/pen-state/s8 <path>/probeNN-*.mjs
```

`Browser.send` retries 429/503 by its `Retry-After`; `Browser.once` sends exactly once
(used for probes that expect a 429/503/404 so they do not wait and retry).

| Script | Block | What it does |
|--------|-------|--------------|
| `s8lib.mjs` | — | Shared helpers: `makeWorld`, `minimalPdf`, `docForm`, `pickType`, `authorUnits`. |
| `probe00-connect.mjs` | — | Sign-in smoke test for every S8 account. |
| `probe01-landscape.mjs` | — | Per-account permissions + ORG data survey (document states, types, routes, counterparties, appeals, cases). |
| `probe10-routes.mjs` | 1 | Decision attacks: wrong role, stale/forged `submittedAt`, non-participant, author-own, replay, decline-after-approve; creation validation. |
| `probe11-routes-matrix.mjs` | 1 | Status-transition matrix + decision race (8× concurrent approvals). |
| `probe19-annex-race.mjs` | 2/19 | 8× concurrent annex creation on one draft → xmin serialization, no duplicate numbers. |
| `probe15-savedroutes.mjs` | 15/17 | Saved-route isolation (others' personal→404, shared without `documents.routes`→403), name race, own_account reset→400. |
| `probe18-maintenance.mjs` | 18 | Live maintenance window: Announced→ReadOnly→Full; surface checks, bypass begin, cross-account bypass-cookie rejection; always ends the window in `finally` (dead-man `EndsAutomatically`). |
| `probe19b-capeace.mjs` | 19 | Count-then-insert cap race: pre-fill saved routes to 49, fire a 40-way concurrent burst at the 50 boundary, measure final count, then delete every created route. |
| `probe21-concurrency.mjs` | 21 | Proves the client issues genuinely concurrent requests (8 parallel GETs overlap) — validates the race methodology. |
| `probe20-audit.mjs`, `probe20b-leak.mjs`, `probe20c-changes.mjs`, `probe20d-signer.mjs` | 20 | Audit-trail reads: filter/injection/paging robustness, masked `Changes`, signer-comment masking. |
| `probe22-news-cleanup.mjs` | 16 | Cleanup of leftover saved routes + annex-race draft; attempted (inconclusive) news view/reaction inflation probe. |

All created artifacts are cleaned up by the scripts except two completed documents the
product offers no delete for (see the report's "Left changed" section).
