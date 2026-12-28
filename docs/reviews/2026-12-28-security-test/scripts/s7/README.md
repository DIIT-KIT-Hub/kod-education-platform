# Scripts of stream S7

`r.sh SCRIPT.mjs` runs one beside the stack (state in `/root/pen-state/s7`). Shared: `lib.mjs`, `common.mjs`, `inventory.json`.

- `targets.sh`, `sql.sh` - read-only SQL (one real object per kind; ad hoc reads)
- `01-matrix.mjs`, `an.mjs`, `an2.mjs` - reads by identifier across organizations and their summary
- `02-guest.mjs`, `03-guest-sweep.mjs` - a guest before, during and after a route; corrections; chats; every other address
- `04-former.mjs`, `04b-former-guest.mjs` - a former member, then the same person as a guest
- `05-units-admin-across.mjs` - administrator elsewhere, units, a nested organization, two organizations
- `06-live-caches.mjs` - both audit trails, SignalR, lost rights, 304
- `07-identifiers.mjs`, `08-administrator.mjs`, `09-own-objects.mjs` - spellings, bodies, oracles, sub-resources, cleaning up
- `results.json` - every row (`ok: false` = not as the script expected; the report explains each)
