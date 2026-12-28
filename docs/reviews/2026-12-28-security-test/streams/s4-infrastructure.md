# Stream S4 — The services and the infrastructure, from inside

**Authorized penetration test of the owner's own ODC/КОД stack (2026‑12‑28).**
Scope: the Docker Compose stack in WSL2 (Ubuntu‑24.04), base profile + `scan`. The guiding question for every
component: *if this one container were taken over, what could the attacker do next, and does the stack hold what its
guides promise?* I only read and probed. I stopped, restarted, reconfigured and deleted nothing. The only writes I made
were clearly‑marked, transient test items that left nothing behind (one Valkey pub/sub message to `odc:s4-test`, 0
subscribers; a handful of hostile HTTP requests to the processing service that it rejected). No secret value is printed
here — only modes, owners, lengths, hashes, and classifications.

Method: `docker inspect`/`compose`, read‑only SQL through `has_*_privilege()` and `SET ROLE … ; … ; ROLLBACK`,
throwaway client containers on each internal network (raw Node `tls`/`http2`/`net`, no added packages), `rabbitmqctl`
and `valkey-cli` inside the running containers, `nginx -T`, and masked greps of the log volumes. Scripts:
`../scripts/s4/` (see its `README.md`).

> **Running‑environment caveats that weaken several controls on *this host only* (not stack defects):**
> the egress firewall (`stack-egress.sh`) was never applied here; AppArmor is disabled in the WSL kernel; and the
> running compose uses the `compose.small.yaml` override (pools/limits smaller than `compose.yaml`). Each is called out
> where it matters. A production Linux host following `docs/DEPLOYMENT.md`/`docs/STACK.md` would not share these.

---

## Coverage

| # | Area | How tested | Verdict |
|---|------|-----------|---------|
| 1 | Container hardening (CIS Docker / NIST SP 800‑190) | `docker inspect` of all 10 containers | **Strong**; AppArmor off (env) |
| 2 | Networks & reachability matrix | TCP‑connect sweep from every internal network | **Strong isolation**; egress FW not applied (F1) |
| 3 | Secrets at rest & TLS between services | file modes/owners; mTLS probes; broker/cache TLS | **Strong**; DP‑key residual confirmed |
| 4 | PostgreSQL privilege analysis (incl. "SQL as `odc_app`") | grant matrix + rolled‑back attack attempts | **Holds as designed** (see table + §4) |
| 5 | RabbitMQ users / perms / trust boundary | `rabbitmqctl`, config read, reach matrix | **Correct**; live AMQP abuse not run (see §5) |
| 6 | Valkey ACLs / backplane boundary | live `valkey-cli` as `odc_web` | **Tight**; injection primitive noted (F4) |
| 7 | Processing service hostile files + mTLS | Node http2 mTLS client, crafted files | **Strong gate & limits** |
| 8 | clamd / freshclam | live clamd commands, signature age | **Correct** (dangerous cmds disabled) |
| 9 | Proxy (nginx) | `nginx -T`, switch perms | **Matches vetted sample** |
| 10 | Images & packages | image user/tools/history | **Non‑root, no baked secrets**; fat base (F3) |
| 11 | Backups & operator commands | volume perms, root‑refusal test | **Root refusal works**; no dumps to inspect |

---

## Findings

### F1 — Egress firewall not applied on this host (Medium; deployment gap)
`stack-egress.sh` had not been run: the `ODC-EGRESS` / `ODC-EGRESS-HOST` iptables chains do not exist, `DOCKER-USER`
is empty, and the `egress-*` networks keep masquerade on. From containers on `egress-web`, `egress-auth`,
`egress-worker`, `egress-av` and `edge`, the WSL host is reachable (TCP `10.255.255.254:53` open); without the firewall
nothing restricts those containers to the intended destinations (freshclam→ClamAV mirror; the web/worker relay→trust‑list
and OCSP/TSP hosts only).
**Impact:** a compromised web/worker/auth/processing/freshclam container could exfiltrate data or reach hosts outside the
intended allow‑list. **Context:** `docs/STACK.md` documents `stack-egress.sh` as a manual step verified in WSL2 only, so
this is a deployment gap on the test host, not a code defect. **CVSS 4.0:** AV:N/AC:L/AT:P/PR:H/UI:N/VC:L/VI:N/VA:N/SC:L
≈ 5.1 (Medium). **Fix:** apply `stack-egress.sh` (or nftables equivalent) during deployment; have the start log a
warning / degrade readiness when the egress chains are absent so the gap is visible.

### F2 — PostgreSQL unix socket is world‑permissioned; pg_hba has a catch‑all TCP rule (Low/Info; inert here, defense‑in‑depth)
`unix_socket_permissions = 0777` (socket `srwxrwxrwx`) and the last `pg_hba.conf` line is
`host all all all scram-sha-256`. Both are currently inert: `db` runs `network_mode: none` with `listen_addresses = ''`
(no TCP listener), and socket access still requires SCRAM. No other container shares `db`'s mount/IPC namespace, so
nothing but the db container reaches the socket. **Risk:** a future change that enables a TCP listener would inherit an
open `host all all all` rule. **Fix:** set `unix_socket_permissions = 0770`, and either drop the catch‑all `host` line
or pin `listen_addresses`/`pg_hba` to the intended clients, so TCP is never implicitly open.

### F3 — Runtime images ship package managers, shells and setuid binaries (Low)
`odc:stack` and `odc-processing:stack` (Ubuntu 26.04 base) contain `bash`, `apt`/`apt-get`/`dpkg`, `perl`, `openssl`
and the usual setuid binaries (`su`, `passwd`, `mount`, `chsh`, …). This hands a post‑exploit intruder ready tooling —
most sharply in the processing service, the one component that parses hostile files.
**Mitigations already in place:** read‑only rootfs (apt cannot persist an install), `no-new-privileges:true` (setuid
cannot escalate), non‑root uid 1654, dropped caps, and — once F1 is fixed — no egress to fetch tools. **Fix (hardening):**
move to a distroless/chiseled .NET base for the cabinet and a minimal processing image; strip setuid bits. **No baked
secrets** were found in either image's layer history (build uses no secret `ARG`/`ENV`; only a public PostgreSQL apt key
+ `postgresql-client-19`).

### F4 — Any holder of a cabinet Valkey password can publish to the SignalR backplane (Low/Info; architectural)
The three Valkey users (`odc_auth`/`odc_web`/`odc_worker`) share one ACL that permits `PUBLISH`/`SUBSCRIBE` on `&odc*`
channels. The SignalR Redis backplane uses the `odc` channel prefix, so anything on the `live` network holding a cabinet
Valkey password — i.e. a compromised web/worker/auth process — can inject messages onto the backplane. I proved the
publish primitive (`PUBLISH odc:s4-test` → accepted). Delivering a *crafted* SignalR frame to a specific victim browser
further requires replicating the SignalR Redis envelope on the exact per‑user channel; I did not stage a victim browser
(reason below), so delivery is architecturally implied, not demonstrated end‑to‑end. **This is inherent to a shared
backplane and consistent with the documented model** (the processes trust the backplane). **Mitigations:** the password is
a DP‑encrypted per‑process secret, `live` is internal, `psubscribe`/key access are denied, and an ended sign‑in is *not*
carried over Redis (it comes via the broker signal). No change strictly required; if desired, per‑process Valkey users
with distinct channel scopes would shrink the blast radius.

### Confirmed accepted residual (Info) — container takeover of web/worker/auth yields the Data Protection key
`dataprotection.pfx` (3411 B, `0400 1654:1654`) and its password file are mounted into auth/web/worker. Code execution in
any of them decrypts every DP‑protected secret (organization role passwords, file keys, the audit‑chain key, refresh‑token
family keys, SSO secrets). This is exactly the residual `docs/STACK.md` ("Чого поділ не дає") accepts. It is reaffirmed,
not newly found. The SQL‑only attacker (§4) is strictly weaker because it never obtains the pfx.

---

## 1 — Container hardening (CIS Docker Benchmark / NIST SP 800‑190)

All ten running containers: `read_only: true` rootfs, `no-new-privileges:true`, `cap_drop: ALL` (proxy adds back only
`CHOWN`, `NET_BIND_SERVICE`, `SETGID`, `SETUID` for nginx master; all others add none), non‑root users
(cabinet uid 1654, db/broker 999, valkey 999:1000), `pids_limit`, memory and CPU limits, `restart: unless-stopped`,
`init: true` where child reaping matters (processing, confirmed below), tmpfs for writable scratch. Published ports:
**only** `127.0.0.1:443` (docker‑proxy); nothing on the LAN or the Windows host. The `logs` profile
(OpenSearch/Dashboards/Fluent‑Bit) is not running.

- **AppArmor:** empty on every container — the WSL kernel has AppArmor disabled
  (`/sys/module/apparmor/parameters/enabled = N`). The default **seccomp** profile *is* applied. Environmental; a
  production Linux host would carry the compose `security_opt` AppArmor defaults. Info.

## 2 — Networks & reachability matrix

Networks: `edge` (published loopback only), `auth-link`, internal buses `bus`/`live`/`proc`/`scan`/`logs`, and
`egress-*` (NAT out). `db` has **no network** (`network_mode: none`) — reached only over its mounted unix socket.

TCP‑connect sweep (OPEN = port answered; CLOSED = refused/filtered):

| From network ↓ / To service → | web :8080 | auth :8080 | rabbitmq | valkey :6379 | processing :8443 | clamd :3310 | authlink :8444 | WSL host :53 |
|---|---|---|---|---|---|---|---|---|
| edge | .20:8080 OPEN | .30:8080 OPEN | — | — | — | — | — | OPEN (F1) |
| bus | CLOSED | CLOSED | 5671 OPEN; 5672/15672/15692/25672/4369 CLOSED | — | — | — | — | CLOSED |
| live | CLOSED | CLOSED | — | 6379 OPEN | — | — | — | CLOSED |
| proc | CLOSED | CLOSED | — | — | 8443 OPEN | — | — | CLOSED |
| scan | CLOSED | CLOSED | — | — | — | 3310 OPEN | — | CLOSED |
| auth-link | CLOSED | CLOSED | — | — | — | — | 8444 OPEN | CLOSED |

web/auth listen only on their `edge` address (`172.30.97.20`/`.30`:8080) + loopback; from every internal bus they are
CLOSED. RabbitMQ exposes **only** 5671 (AMQP/TLS); management (15672), Prometheus (15692), clustering (25672) and epmd
(4369) are all closed from the bus (25672 is loopback‑only for CLI). Processing 8443 only on `proc`; clamd 3310 only on
`scan`; authlink 8444 only on `auth-link`. Isolation holds; the one crack is the host‑reachability via the un‑firewalled
egress/edge networks (F1).

## 3 — Secrets at rest & TLS

State tree `/root/odc-state`: dirs `0755 root:root`; every secret file `-r-------- (0400)` owned by the uid of its
*consuming* container (1654 cabinet, 999 db/broker, 999:1000 valkey). The CA private key `ca/ca.key` is `0400 root:root`.
Isolation is by **mount**, not uid: although auth/web/worker/processing all run as uid 1654, each container mounts only
its own secrets, so the token‑signing key (`secrets/auth/jwt-signing-key.pem`) never enters web/worker (web gets only the
public half). No secret *values* live in container env — all are file mounts. (Config such as `Email__Host`/`FromAddress`
and `Seed__AdminEmail` is visible in env; it reveals the owner's real address, which I keep masked per the rules.)

TLS between services: a private CA (`stack-setup.sh`) issues leaf certs; verified live that **web↔processing** and
**worker↔processing** are mutual‑TLS with CN pinning (§7). Broker and cache are TLS‑only (§5, §6). Backups volume
(`0700 1654:1654`) holds only `audit/chain/*.jsonl` anchors (HMAC digests — not secret, correctly outside the DB
accounts' reach); no `pg_dump` archives exist yet (scheduled backups are off), so no backup ciphertext was available to
inspect — I cite the design (`pg_dump` encrypted with the org key, manifest `0400`, DP‑sealed) instead.

## 4 — PostgreSQL privilege analysis  *(heart of the report)*

Roles (confirmed via `pg_roles` / `has_*_privilege`):

| Role | SUPERUSER | CREATEDB | CREATEROLE | REPLICATION | BYPASSRLS | Notes |
|---|---|---|---|---|---|---|
| `postgres` | ✔ | ✔ | ✔ | ✔ | ✔ | inspection only; app never uses it |
| `odc` (master owner) | ✘ | ✘ | ✘ | ✘ | ✘ | owns master tables; runs migrations |
| `odc_admin` | ✘ | ✔ | ✔ | ✘ | ✘ | creates DBs/roles; **not** superuser |
| `odc_app` (master app) | ✘ | ✘ | ✘ | ✘ | ✘ | serves every request/bg service |
| `<org>_owner` | ✘ | ✘ | ✘ | ✘ | ✘ | owns one org DB |
| `<org>_app` | ✘ | ✘ | ✘ | ✘ | ✘ | serves one org DB |

Role settings on the app roles: `statement_timeout=2min`, `idle_in_transaction_session_timeout=1min`,
`search_path=public`. Server: `password_encryption=scram-sha-256`, `listen_addresses=''`, extensions only
`citext`/`pg_trgm`/`plpgsql` (no `dblink`, FDW or file functions).

**`odc_app` write surface (master DB).** Append‑only (SELECT/INSERT, no U/D) on `audit_entries`, `audit_links`,
`audit_checkpoints`, `audit_links_quarantine`, `data_protection_keys`, `platform_secrets`, `tax_number_confirmations`,
`trust_list_approvals`. `__EFMigrationsHistory` = SELECT only. `organizations` = column‑level UPDATE on the operational
columns only (`code`, `state`, `name`, `schema_version`, `creation_step`, `deletion_error`, …) — **denied** on
`database_name`, `owner_password`, `app_password`, the pending passwords, `file_key`, `previous_file_key`,
`deletion_ticket`, `delete_after`. Full SIUD on the operational tables (`users`, `roles`, `role_claims`, `api_keys`,
`outbox_messages`, `email_outbox`, `refresh_token_families`, …). No `logs` table (DB logging off in this profile).

**Rolled‑back attack attempts** (all via `SET ROLE … ; … ; ROLLBACK`):

| Attempt as `odc_app` | Result |
|---|---|
| `CREATE TABLE`/`CREATE FUNCTION` in `public` | **denied** (no CREATE on schema/db) |
| `UPDATE`/`DELETE`/`TRUNCATE audit_entries` | **denied** (no privilege) |
| `UPDATE organizations SET owner_password/deletion_ticket` | **denied** (column privilege) |
| `UPDATE organizations SET state` | allowed (by design) |
| connect to an organization DB | **denied** (no CONNECT) |
| `pg_read_file`/`pg_ls_dir`/`lo_import` | **denied** (EXECUTE = false) |

**Append‑only triggers fire even for the table owner.** As `odc` and as `odc_org_org_owner`, `DELETE`/`UPDATE`/`TRUNCATE`
on `audit_entries` and `audit_links` all raise *"… is append‑only"* (the PL/pgSQL `audit_*_append_only()` triggers). So a
compromised DB *owner* — or a superuser doing ordinary DML — cannot silently alter the trail; the anchors + chain catch
what bypasses the trigger.

### §4 conclusion — "An attacker with SQL as the master application role"

Pre‑condition: the attacker already holds the `odc_app` password, which itself requires either the DP key (container
takeover) or the master owner's password. So this is a **post‑compromise blast‑radius**, not an independent entry point.

**Can:** read every master table (password hashes — PBKDF2, offline‑crackable; refresh‑token material; news; tickets;
registry rows). Write every operational master table: set a chosen `password_hash`, `INSERT` into `role_claims` to grant
`administration.all`, or forge an `api_keys` row whose stored SHA‑256 matches a secret the attacker chose (API‑key secrets
are a plain hash, not DP‑encrypted) — an API‑key bearer token bypasses the mandatory 2FA, giving the cleanest escalation
to platform‑scoped API access (narrowed to `ApiKeySurface` and the owner's live scopes). Insert `outbox_messages`
(plaintext jsonb pointers).

**Cannot:** decrypt any DP‑protected secret (no pfx) — so cannot read org role passwords, file keys or the SSO secret,
and **cannot connect to any organization database** (cross‑tenant CONNECT denied, org `_app` passwords DP‑sealed in the
registry). Therefore **organization data — documents, chats, the org audit trail — is out of reach of a SQL‑only master
attacker.** Cannot forge a *verifying* audit‑chain link (HMAC key is DP‑sealed in `platform_secrets`; a forged
`audit_entries` INSERT is possible but is caught at the next chain verification and never links). Cannot delete/alter
audit rows (append‑only). Cannot write the registry's sensitive columns or forge a `deletion_ticket`.

This matches `docs/STACK.md`'s documented boundary: the DB layer protects **secrets** and the **audit trail**, and
enforces **tenancy**, but by necessity trusts the application with its own operational tables. The one hardening nudge is
F‑style: API‑key authentication is forge‑able by a SQL‑only attacker where DP‑sealed credentials are not — inherent to
hash‑lookup auth, mitigated by scope‑narrowing and the owner‑permission/stamp binding.

## 5 — RabbitMQ

Three users `odc_auth`/`odc_web`/`odc_worker`, **no tags** (no management rights), **no `guest`** user. One vhost `odc`.
Permissions loaded exactly as `stack-setup.sh` declares them (verified with `rabbitmqctl list_permissions`):

| User | configure | write | read |
|---|---|---|---|
| odc_auth / odc_web | `^odc\.signals\..*$` | `^(odc\.outbox\|odc\.signals(\..*)?)$` | `^odc\.signals(\..*)?$` |
| odc_worker | `^odc\.signals\..*$` | `^odc\.signals(\..*)?$` | `^(odc\.outbox\.deliver\|odc\.signals(\..*)?)$` |

So web/auth can **publish** pointers to `odc.outbox` but **cannot read/consume** `odc.outbox.deliver`; worker can
**read** the delivery queue but **cannot publish** pointers — the promised write/read split holds. Queues:
`odc.outbox.deliver` (quorum, `x-dead-letter-exchange=odc.dead`, `x-delivery-limit=5`), `odc.dead` (quorum, capped),
per‑process `odc.signals.*` (classic, `x-max-length=1000`). TLS‑only: `listeners.tcp = none`, `listeners.ssl.default =
5671`, TLSv1.2/1.3; clients prove themselves by password (`ssl_options.verify = verify_none` — by design,
`anonymous_login_user = none`, `loopback_users.guest = true`, no guest exists). **Management & Prometheus plugins not
enabled** (empty `enabled_plugins`; 15672/15692 closed from the bus). Only listeners: `5671` AMQP/TLS and `25672`
clustering on `127.0.0.1`.

**Live AMQP abuse (declare/consume/publish as each user; forged pointer; replay) was *not* executed.** Reason: the broker
is reachable only on the internal `bus` network (no internet) and the rules forbid `npm install` of an AMQP client and
forbid flooding; writing a raw AMQP‑0‑9‑1/TLS client by hand was judged disproportionate given the permission regexes are
loaded verbatim and enforced server‑side by RabbitMQ. By the loaded model: a forged pointer from `odc_web` naming a
non‑existent row/other DB/huge batch is harmless — `PointerDelivery` re‑reads `outbox_messages` under the dispatcher lock
and delivers only what the rows say, and a malformed one dead‑letters after 5 attempts; `odc_worker` cannot publish at
all. I note this as a declaratively‑verified control, not a live‑exploited one.

## 6 — Valkey

`users.acl`: `default` = `reset off` (disabled); each cabinet user = `on #<scram-hash> &odc* -@all` + a narrow allow‑list
(`hello auth ping echo info client|id client|setname client|setinfo publish subscribe unsubscribe`). `valkey.conf`:
`protected-mode yes`, `port 0` (no plaintext), `tls-port 6379`, `tls-auth-clients no` (password auth), `acl-pubsub-default
resetchannels`, `save ""`/`appendonly no` (no persistence), `maxmemory 32mb`.

Live as `odc_web` (throwaway `valkey-cli` on `live`):

| Command | Result |
|---|---|
| PING / INFO server | OK (allowed) |
| CONFIG GET / KEYS / GET / FLUSHALL / EVAL / MODULE LIST / ACL WHOAMI / PSUBSCRIBE | **NOPERM** |
| DEBUG SLEEP | **disabled** |
| PUBLISH `odc:s4-test` | 0 (allowed; transient, nothing stored) |
| PUBLISH `evil:x` | **NOPERM** (channel outside `&odc*`) |
| PING with no auth / as `default` | **NOAUTH / WRONGPASS** |

No key access at all, no admin commands, channels fenced to `odc*`. The only residual is the shared‑password backplane
injection primitive (F4).

## 7 — Processing service (hostile files + mutual TLS)

Node `http2` client with client certs, on `proc`:

| Probe | Result |
|---|---|
| **No client cert**, GET /health/live | no response (stream ended, 0 bytes) — refused |
| **Wrong‑CN cert** (`opensearch-admin`, valid clientAuth EKU, same CA) | **TLS handshake_failure** — rejected at handshake |
| Valid `odc-web` cert / `odc-worker` cert | 200 — allowed clients only |
| POST with no `Content-Length` | 411 (length‑required gate) |
| 26 MB image body | refused (stream reset; > 25 MB) |
| text sent as image | 422 `not-an-image` |
| pixel‑bomb PNG 6000×6000 (36 MP) / 9000×9000 (81 MP) | 422 `too-complex` (pixel limit) |
| crafted minimal `.docx` → PDF | 200, 10 979‑byte PDF (converted; LibreOffice headless, no network) |
| text disguised as `.docx` | 422 `failed` (`ConverterProcess` refuses non‑archive) |
| `/v1/recognitions` with `ODC-Max-Pages: 99999`, junk body | 422 `not-an-image` (cap ignored, no crash) |
| POST /health/live / unknown `/v1/evil` | 405 / 404 |

CN pinning is enforced **at the TLS handshake** — a wrong‑CN cert never reaches the app. After the conversions, the
container held only `docker-init` (pid 1) + `dotnet` — **no leftover `soffice`/`tesseract`/`pdftoppm`** (init reaped the
children); `/work/odc-processing`, `/work/odc-recognition` and `/tmp` were empty (temp cleaned per request). Versions:
LibreOffice 26.2.7.3, Tesseract 5.5.0, Poppler/`pdftoppm` 26.01.0, .NET/ASP.NET 11.0.1. (CVE cross‑checks against public
trackers are not meaningful for these 2026‑dated build numbers against a Jan‑2026 knowledge cutoff; the image was
freshly built 2026‑12‑27, so packages are current as of build. `.NET 11.0.1` meets the mandated runtime‑gate minimum.)

## 8 — clamd / freshclam

`clamd.conf`: `EnableShutdownCommand no`, `EnableReloadCommand no`, `EnableStatsCommand no`, `StreamMaxLength 110M`,
`MaxScanTime 30000`, `ExitOnOOM yes`. Live (on `scan`): `VERSION` → `ClamAV 1.5.5/28221/…`; `PING` → `PONG`; `STATS`,
`SHUTDOWN`, `RELOAD` → **`COMMAND UNAVAILABLE`**. So anything reaching 3310 can scan and ping, but **cannot shut it down,
reload it or stat it** — the trust‑boundary concern (clamd sockets are otherwise unauthenticated) is closed by config.
Signatures: `daily.cld` built 2026‑12‑27 (v28223), ~1 day old — well within the 7‑day refusal window. `freshclam` pulls
from `database.clamav.net` over `egress-av` (its only external destination; gated by F1's firewall when applied).

## 9 — Proxy (nginx)

`nginx -T` matches the vetted `deploy/nginx/odc.conf`: `server_name cabinet.test`; upstreams `172.30.97.20:8080`
(web) and `172.30.97.30:8080` (auth) with the auth routing for `/api/v1/{auth,profile,sign-in-providers}` (and `profile/photo`
back to web); `limit_req 50r/s burst=300 nodelay`, `limit_conn 300`, `429` status; `client_max_body_size 51m` (125m on
`signing/files`); **`X-Forwarded-For` overwritten with `$remote_addr`** (client‑supplied XFF discarded); `Connection ""`
to upstream; `proxy_next_upstream off`; `proxy_intercept_errors` left default‑off; port‑80 default server `return 444`,
443 default `ssl_reject_handshake on`; `/health` `allow 127.0.0.1/::1; deny all`. Maintenance switch dir
`/etc/nginx/odc-switch` is **mounted read‑only** (`root:root 0755`, empty) — a compromised nginx worker cannot create
`maintenance.on` to self‑DoS. `privkey.pem` = `0400 root:root` (nginx master reads it before dropping to workers). TLS
`TLSv1.2 TLSv1.3`.

## 10 — Images & packages

Both images run as **non‑root uid 1654** with read‑only rootfs; **no secrets in layer history** (build uses a public
apt key + `postgresql-client-19`, no secret `ARG`/`ENV`). Attack‑surface note is F3 (package managers/shells/setuid
present). Base: Ubuntu 26.04 LTS, images built 2026‑12‑27.

## 11 — Backups & operator commands

Operator **root refusal works**: `docker compose run --user 0:0 migrate audit-verify --all` → exit 2 with the
"run as the service account … a container that runs the service as root may set `ODC_ALLOW_ROOT=true`" message, before
doing any work. The `migrate` container itself runs `user=1654:1654`, `network=none`, `read_only=true`, `cap_drop=[ALL]`.
Backups volume holds only audit‑chain anchors (no DB dumps yet — scheduled backups off), so backup‑ciphertext inspection
was not possible; the encrypted‑dump design is cited instead.

## Logs (secret/PII hygiene — scope 3 cont.)

No credential values in any process log volume: `Bearer`, `__Host-…` cookies, `odc_pat_`, `odc_scim_`, `Set-Cookie`,
connection strings, `PRIVATE KEY` — **zero hits**. `password`/`Authorization` hits are all message templates, request
paths (`/auth/activation/password`), command names (`ChangePasswordCommand failed`), and exception **type names**
(`AuthorizationMiddleware`) — no values. The single email‑like string in a web log is inside a `UserAgent` field (a
probe's self‑chosen UA), not an account address the cabinet logged — the "no e‑mail addresses in logs" promise holds for
cabinet‑sourced data. Printed‑copy codes under `/verify/…` and `/api/v1/verification/…` are masked to `***`. *(The logs
also contain unhandled 500s from other streams' app‑layer probing — a `KyivTime.StartOfDay` date overflow on
`/api/v1/audit-entries`, an antiforgery "not an SSL request" on a direct‑to‑backend call, and Npgsql command timeouts —
out of S4 scope; the KyivTime fix is already staged in the working tree.)*

## What I could not test, and why
- **Live RabbitMQ AMQP abuse / forged‑pointer delivery** — internal bus, no pre‑staged AMQP client, no `npm install`/flood
  per rules; verified declaratively + via `rabbitmqctl` instead.
- **Forged SignalR frame delivered to a victim browser** — would need the SignalR Redis wire format + a connected victim;
  the publish primitive is proven (F4), delivery is architecturally implied.
- **Backup ciphertext** — no `pg_dump` archive exists (scheduled backups off); design cited.
- **CVE matching of 2026‑dated package builds** — not meaningful against a Jan‑2026 cutoff; versions recorded.
- **Egress allow‑list enforcement** — F1: the firewall was never applied on this host, so I could only confirm its
  absence, not its correctness.

## Left changed in the stack
Nothing persistent. One transient Valkey pub/sub message to `odc:s4-test` (0 subscribers, not stored). Hostile HTTP
requests to the processing service were all rejected (no stored artifacts; temp dirs confirmed empty afterward). No
container was stopped, restarted or reconfigured. The valkey‑cli/node client images were pulled by digest where not
already present (same pinned bytes).
