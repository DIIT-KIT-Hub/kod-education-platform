# S4 infrastructure probes

Read‑only / harmless probes for the ODC Compose stack in WSL2. They stop, restart, reconfigure and delete nothing.
The only writes are a transient Valkey pub/sub message and HTTP requests the processing service rejects.

Run from the WSL repo clone (`/root/odc`) as root. Node‑based probes (`.mjs`) run inside throwaway client containers on
the relevant internal network; copy them to a WSL‑filesystem path first (they are bind‑mounted into the container):

```
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash <script> 2>&1 | tr -d '\0'
```

| Script | Scope | What it does | Writes anything? |
|---|---|---|---|
| `01-baseline.sh` | — | container/compose inventory, running profiles | no |
| `02-inspect.sh`, `02b-inspect-top.sh` | 1 | hardening flags (caps, ro rootfs, no-new-privs, user, limits, init) | no |
| `03-networks.sh` | 2 | network list, memberships, masquerade/internal flags | no |
| `04-reach.sh` | 2 | TCP‑connect reachability sweep from each internal network | no |
| `05-pg-enum.sh` | 4 | PostgreSQL role/attribute enumeration, rolconfig, extensions, pg_hba | read‑only SQL |
| `06-pg-privs.sh`, `06b-pg-fullgrants.sh` | 4 | per‑table grant matrix via `has_*_privilege()` | read‑only SQL |
| `07-pg-attacks.sh`, `07b-…`, `07c.sh` | 4 | attack attempts via `SET ROLE … ; … ; ROLLBACK` (CREATE, audit U/D, registry cols, cross‑tenant, file funcs, append‑only triggers) | all rolled back |
| `08-secrets-at-rest.sh` | 3 | state‑tree modes/owners, env‑var secret scan, backups/data volume perms | no |
| `09-rabbit-enum.sh` | 5 | `rabbitmqctl` users/tags/vhosts/perms/queues, plugins, listeners, config | no |
| `10-valkey.sh` | 6 | ACL file (hashes masked) + live `valkey-cli` command enforcement as `odc_web` | 1 transient `PUBLISH odc:s4-test` |
| `11-processing.mjs`, `11b.sh` | 7 | Node http2 mTLS gate + hostile files; then leftover‑process/temp/version check | rejected HTTP reqs only |
| `12-clamd.mjs` | 8 | live clamd VERSION/PING/STATS/SHUTDOWN/RELOAD + signature age | no |
| `13-proxy-images.sh` | 9,10 | `nginx -T` key directives, switch perms, image user/tools/history | no |
| `14-operator-logs.sh` | 11,3 | operator root‑refusal (`--user 0:0`), migrate config, masked log secret/PII scan | no (refused command) |
| `15-log-context.sh` | 3 | classifies `password`/`Authorization`/email log hits (masked) as templates vs values | no |

Key results are summarised in `../../streams/s4-infrastructure.md`.

Notes:
- `.mjs` probes use only Node built‑ins (`tls`, `http2`, `net`, `zlib`) — no package installs.
- Certs/passwords are read from `/root/odc-state` mounted read‑only inside the client containers; never printed.
- `04-reach.sh` only does TCP connects (no payload) and never touches the Windows `localhost:5432`.
