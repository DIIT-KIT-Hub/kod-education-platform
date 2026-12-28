# Stream S3 scripts — hostile input

Probes for the S3 report (`../../streams/s3-hostile-input.md`). They run against the local stack only.

## How to run

```bash
# One probe inside WSL (writes its log to /root/pen-state/s3/out/<name>.log and prints it):
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- \
  bash /mnt/c/.../docs/reviews/2026-12-28-security-test/scripts/s3/r.sh <probe>.mjs [arg]
```

`r.sh` wraps `tools/run.sh` (a `node:24` container, `--memory 512m`, mounts: `/state`=state folder, `/tool`=`tools/DemoData`,
`/scripts`=this folder read-only, `/data`=the data volume read-only, `/out`=state `out/`). The demo password comes from
the env file the harness prepared; scripts never print a secret.

## Files

- `lib.mjs` — shared: `enter(email)` (sign in, cache cookies, refresh on 401), `ask()` (send, wait out 429/503, refresh
  once on 401), `say()` (prints + logs; redacts any non-demo e-mail), `made()` (records created objects).
- `fixtures.mjs` — collects one id per kind (unit, document, chat, journal, …) → `/state/fixtures.json`.
- `lists.mjs [substr]` — the generic list fuzzer: hostile `SortBy`, text filters (quotes/comments/ILIKE/surrogates),
  dates, numbers, uuids, enums, paging extremes; flags 5XX, >2 s, unescaped wildcards, unknown keys that change order.
- `injection.mjs` — search-term injection (trigram + full text) and the export formula neutralizer.
- `uploads.mjs` / `uploads2.mjs` — image upload abuse (EICAR, SVG-as-PNG, 900 MP header) on photo + news media.
- `ssrf.mjs` — webhook address filter (12 bad URLs) + one rebinding name created/tested/deleted.
- `extract-spec.mjs` — reads the client OpenAPI types → `spec.json` (every operation's method/path/query/body).
- `egress.sh`, `verify-clean.sh`, `peek.sh`, `setup.sh` — read-only stack checks (firewall, leftover objects, progress).

`spec.json`, `demo-data.json`, `cookies.json`, `fixtures.json`, `created.txt` and `out/` live in the state folder
(`/root/pen-state/s3`), not in the repo.
