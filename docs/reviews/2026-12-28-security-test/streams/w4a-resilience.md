# W4-A: fault tolerance and the services' failure modes

State: **finished**. What is not here was not run ("Not tested").
Scripts: `../scripts/w4a/`. Machine: the WSL stack of 2026-12-28, one failure at a time unless said otherwise.

## Part 1: a service away

| Service | Failure | Observed | Back after | Verdict |
|---|---|---|---|---|
| auth | stop | With a valid access token the addresses of web answer 200. A renewal: 503 `sign_in_unavailable`, `Retry-After: 2`, no `Set-Cookie`. Addresses of auth: nginx's own 502 page after ~3 s, no `Retry-After`. Readiness of web: Degraded (`auth-server`) | 22 s | held; see W4A-01 |
| auth | pause | 15 renewals at once of one person: all 503 after ~6.1 s. Addresses of auth: no answer within 8 s (the proxy's limit is 120 s) | 31 s | renewals bounded; others during the hang: below |
| auth | `docker kill` | Stays down: Docker takes `docker kill` for a stop by hand and does not restart | by hand, 22 s | behaviour of Docker, not of the product |
| processing | main process killed from the host (a crash) | Docker restarts it | 3 s, healthy 6 s | held |
| web | stop | `/` and the API: nginx's 504 or 502 in HTML, without `Retry-After`, HSTS or `nosniff`; `auth/context` 200 with all headers | 27 s | W4A-01 |
| worker | stop, 40 chat messages | Messages accepted; 40 pointers wait in `odc.outbox.deliver`; after the return one collected notification with the count 40 | drained in seconds | held |
| worker | crash in the middle (67 of 100 rows left) | Restarted, went on; the recipient has one notification with the count 100; no dead row, no doubled `origin_id` | 22 s to empty | held: exactly once |
| rabbitmq | stop, 3 messages | Accepted; web and worker Degraded; the dispatcher delivered them after 49 s; after the return count 3, queue empty | 11 s | held |
| valkey | stop | `live/negotiate` 503 `realtime_unavailable`, `Retry-After: 10`; documents 200; web and worker Degraded | 8 s | held |
| clamd | stop | Every upload 503 `scanner_unavailable` after ~5.1 s; Degraded (`antivirus`) | 23 s | held; that no file stays behind: below |

### Rights at the broker and the backplane (tried with each account)

- `odc_web`: writes to `odc.outbox`; reading `odc.outbox.deliver` is refused (403). `odc_worker`: reads; writing is refused (403).
- `odc_web` at Valkey: PUBLISH and SUBSCRIBE on `odc*` only; another channel, GET, SET, KEYS, FLUSHALL, CONFIG, SCRIPT and ACL are NOPERM.

### Corrections of my own runs

- The first round of forged pointers proves only that unreadable bodies are refused: the bodies lacked the field `"v": 1`,
  so all six went to `odc.dead` before any row was looked at. The replay was repeated with right bodies (below).
- The 15 hanging renewals did not show that web serves others meanwhile: the other request was sent after they had ended.
- To end a looping probe I ran a command that kills *every* container of the image `node:24-bookworm-slim`, not only mine.
  Its confirmation line was never printed, so it probably stopped before the kill, but Docker's events no longer reach
  back that far: a probe of another stream running at about 04:43 UTC may have been ended by it.

### Second session (05:20 UTC on)

| Service | Failure | Observed | Back after | Verdict |
|---|---|---|---|---|
| auth | pause | 15 renewals of one person at once: 503 after 5.4–6.4 s; *meanwhile* another person and the same one with a valid token: 18 of 18 answers 200 in 50–520 ms. 45 more: 503 at once (110–190 ms), web does not ask again for 2 s | 32 s; the same session renews with 200 | held |
| auth | crash | 503 `sign_in_unavailable` in 1.1 s, cookies kept | 16 s; the same session renews | held |
| auth | web cut off from `auth-link` | 503 after 6.1 s, cookies kept; a valid token 200. Put back with the same address and names | at once; the same session renews | held |
| broker | 1,100 well-formed forged pointers as `odc_web`: each of 20 waiting rows named ten times, 300 processed rows, 300 unknown rows, 300 unknown databases | All 1,120 followed within 20 s of the worker's start; the recipient's count grew by exactly 20; no dead row, no extra attempt, no restart | – | held |
| clamd | stop | Document and chat 503 `scanner_unavailable`, `Retry-After: 30`, 5.1–10.1 s; no file, row or reservation left | 27 s | held |
| clamd | pause | The same after 30.1 s; four scans at once, others 503 after 10 s; reads of others 311 ms; nothing left | 32 s | held |
| processing | stop | Images 503 `processing_unavailable`, 5.4–20.5 s; a PDF in a chat 200; web and worker Degraded; no fall back; nothing left | 8 s | held |
| processing | pause | Images 503 after 33 s (one) and 5.7–20.8 s (four); nothing left | 16 s | held |
| db | stop | Reads and the public verification 503 `database_busy`, `Retry-After: 10`, 4.4–4.9 s; renewal 503 `sign_in_unavailable`, cookies kept; the page itself 200. All three readiness answers 503 Unhealthy. No answer names internals | db 7 s, all healthy 12 s, no restart; the same session renews | held |
| db | pause | The same codes, bounded but slow: 15.2 s for a list, 60.2 s for the public verification | 12 s | held, slow |

First round of writes over a crash: 30 documents, 30 decisions and 120 messages acknowledged, none missing. It proves less than
it seems: the limits per minute were used up before the crash, so of the kinds only messages were being written at that
moment, and every resent message was answered 429. Repeated below, paced.

### Proxy and two failures at once

| What | Observed | Verdict |
|---|---|---|
| proxy restarted, crashed under reads every 150 ms | 3–4 connections refused or reset, 0.3–0.5 s without service; healthy 7 s; sign-ins go on | held |
| web and auth stopped, switch off | nginx's own 502 (~3 s) and 504 (~5 s) in HTML, no `Retry-After` | W4A-01 |
| web and auth stopped, `maintenance.on` | page 503 HTML, API 503 `maintenance` problem JSON, `Retry-After: 120`, HSTS and `nosniff`, 2–52 ms; the file removed, the folder empty again | held |
| auth + valkey | valid token 200; renewal 503 with cookies kept; negotiate 503; the same session renews afterwards | held |
| db + rabbitmq | 503 `database_busy`; readiness Unhealthy; back without a restart | held |
| worker + rabbitmq, 5 messages | Accepted; nobody delivers without a worker (0 after 70 s, 0 with the broker back); 5 within 1 s once the worker was healthy | held: late, none lost or doubled |
| clamd + processing | image 503 `scanner_unavailable` | held |

### Writes over a crash of PostgreSQL (paced, documents in flight)

`db-writes.sh`: the main process of PostgreSQL killed while one person creates and sends documents, one acknowledges them and
two write in a chat. 15 documents, 15 decisions, 40 messages, *all* answered with success (the slowest 4.5 s: the server
tried again by itself). Afterwards none missing, none twice, no gap in the numbers of the chat, no document without its
participants, nothing waiting or dead in the outbox, no reservation. Three messages sent again with their `ClientId`: 200, still
single. PostgreSQL recovered in 8 s. A restart (`docker compose restart`) with messages only: 54 of 54. **Held.**

### Cold starts in wrong orders

| Order | Observed | Verdict |
|---|---|---|
| proxy, web, worker, valkey, processing, clamd, rabbitmq, db, freshclam, auth | The proxy runs alone and answers 502; web and worker end and are started again by Docker until the database is there (5 and 4 times); `up -d --wait` exit 0 after 57 s; a session of before renews | held |
| worker, db, web, auth, proxy, …, rabbitmq last | The same (worker 6 times), `up -d --wait` exit 0 after 67 s | held |

Without the database a process answers nothing, logs one fatal line and ends with 139 (see W4A-02).

### Part 2: requests cut off in the middle

`cut.sh`, `cut-late.sh`: a 4 MB upload over HTTP/1.1; `web` killed (its main process, from the host) in the middle of the body
and 0 to 1.8 s after its last byte, 12 moments for a chat message with a file and 12 for a document; the client leaving at half.

| What | Observed | Verdict |
|---|---|---|
| The client leaves at half | no row, no reservation, no file, no `.tmp` | held |
| `web` dies during the body | the same; the person sees nginx's HTML 502 | held (W4A-01 for the 502) |
| `web` dies while the upload is checked or stored | no row; the reservation of its bytes stays (W4A-04: at most an hour, by design), once a stored file without a row, which the sweep takes a day later as documented | held |
| `web` dies after the save | the row, its file and no reservation | held |
| The same chat message again (`ClientId`) | always one message | held |
| The same document again after an answer that was received | a second document (W4A-05) | by design, see there |
| 65 rows of my documents against the storage | none names a missing file | held |
| `migrate backup NORD` killed after 3, 4 and 5 s | at most `nord-….tmp`, never a folder under a whole name; the next run 7 s, exit 0: no lock stayed | held |

`web` was healthy again 17–36 s after each crash.

## Part 4: the firewall script live

Own listener on every address of the machine (port 18999), so that "open" differs from "nobody listens". Probes from inside
containers of each project network; one TCP connect, nothing sent.

| Case | Observed | Verdict |
|---|---|---|
| before `apply` | `check` exit 1: "DOCKER-USER does not lead to ODC-EGRESS"; the machine's listener open from all 13 networks, internal ones too | S11-01 as known |
| after `apply` | `check` exit 0; the machine closed from all 13 networks on ports 18999, 22, 443, 2375, 5432; private ranges and 169.254.169.254 refused from the five networks with rules; the internet only on the allowed ports; names resolve as before; no network has IPv6 | held |
| `edge` and `egress-forward` | no rule of a way out: W4A-06 | finding |
| 20 times `apply` under watchers (267 s) | no attempt got through. The kernel limits its ICMP refusals, so a watcher tries about once a second: too coarse alone, see the step check | held |
| `apply` killed before its new rules are in force (3 steps) | the old rules hold, `check` exit 0 and true, the next `apply` closed throughout | held |
| `apply` killed at one of its last steps (4 steps) | closed, `check` exit 1; **the next `apply` opens everything while it builds**: W4A-03 | finding |
| a network made after `apply` | open; `check` exit 1 names it; `apply` covers it | held |
| `DOCKER-USER` emptied | the way out open; `check` exit 1; `apply` repairs | held |
| a foreign ACCEPT before the rules | open; `check` exit 0: W4A-07 | finding |
| `remove` | nothing left, `check` exit 1 | held |
| the stack under the rules | page, sign-in, chat file with its scan, image through the processing service, live connection; `freshclam` downloaded new definitions (28223 → 28224); readiness as before | held |
| `systemd-analyze verify` of the unit | systemd runs in this WSL; only remarks about the modes of files on the Windows drive | held; not installed |

**Step check** (`egress-4-steps.sh`): the tables read after each call of `iptables` that `apply` makes. A second `apply`: 112 of
112 calls with both chains whole. An `apply` after one cut off at `-F ODC-EGRESS`: 100 of 112 calls with *neither* in force.

**The corrected script.** During this run the parent changed `deploy/stack/stack-egress.sh` for W4A-03, 06 and 07. Tried live
(`egress-6-new.sh`): cut at five late steps, the next `apply` is whole after every call (102–104 of 102–104); `edge` and
`egress-forward` are refused; a rule put before the others makes `check` exit 1; the site answers 200.

## Part 3: gentle exhaustion

At most 45 connections, all from one address (the machine's own). "Victim" is another signed-in person who reads the register.
The rules of the firewall were applied. The second runs of "headers" and "slots" were made with `clamd`, `freshclam` and
`processing` stopped.

| What | The attacker | The victim | Ends |
|---|---|---|---|
| headers, a line every 3 s | 45 connections, bytes | 112 of 112 answered 200 | the server closes at 60 s, not at the 15 s the configuration names: W4A-08 |
| bodies, a byte every 5 s, then silence | 45 connections | 271 of 271 | closed about 30 s after the last byte |
| idle keep-alive | 45 connections | 337 of 337 | 60 s |
| HTTP/2: 200 requests on one connection, 50 streams whose body never comes | one connection | 196 of 196 | 128 streams allowed; all 50 closed within 40 s |
| 12 WebSockets of one person that never finish the handshake | 12 connections | 219 of 219 | all closed by the server within 45–50 s |
| 45 reads of one person at once | 45 requests | answered, one of 3.2 s | 45 of 45 answered in 3.3–4.4 s: they wait in the line of that person |
| 45 sign-ins with unknown addresses | 45 requests | 15 of 15 | 15 hashed, 30 answered 503 `server_busy` after 2.3 s |
| 40 connections of one address without a pause | 17 728 requests in 9 s | same address: 22 of 35 answered 429 | served again after 0.2 s |

The last row is the documented limit of nginx per address (50 a second, 300 in reserve; the comment in `odc.conf` says that an
office is one client): one person can hold back the colleagues behind the same address for as long as they go on. Accepted.

## Part 5: logs and trail afterwards

- `audit-verify --all` after all crashes: exit 0; platform 6331, ORG 10638, FUND 1916, NORD 2030 links, all whole.
- The output of ten containers and the log files (about 490 000 lines): none of the stack's 61 secret lines, no `Password=` with a
  value, no `Bearer`, no `eyJ`. One request line of a test program has an address in its own user agent; nobody's address
  was put there by the cabinet.
- PostgreSQL: 3919 connections named `odc`, 1161 `odc-org`, 254 `odc-lock`; no `odc-log`, since the stack keeps no log table.
  Statement text stands only beside errors (36 lines, among them INSERTs with `$1` in place of values). It is PostgreSQL's
  default; `DETAIL` lines named only keys of rows. One statement written by a test's own `psql` holds an address.
- Readiness at the end: auth and worker Healthy, web Degraded by the trust list that waits for the operator, as before.

## Findings

### W4A-02 A failed start leaves the process's memory, with its secrets, on a disk (medium)

- **Cause**: `src/ODC.Web/Program.cs:123-128` logs the failure and rethrows. The unhandled exception aborts the process (exit 139
  as the container's first process), and an abort asks the kernel for a dump. `ulimits: core: 0` (`deploy/stack/compose.yaml:79`)
  and `LimitCORE=0` (`deploy/odc.service:81`) do not stop a kernel whose `core_pattern` is a pipe: it ignores that limit.
- **Reproduction**: `cold.sh` (web or worker before the database). Eleven failed starts, eleven files of 151 MB in the Windows
  user's `%TEMP%\wsl-crashes`, made by WSL's handler. `dumps.mjs`, counts only, in two of them: 13 `Password=` with a value
  each and 8 and 4 `BEGIN PRIVATE KEY`.
- **Impact**: the accounts of the databases and private keys lie outside the state folder, unencrypted, readable by whoever reads
  that folder or its backup. Every start without a database is enough. **Proven for WSL.** On an Ubuntu server the pattern is
  usually a pipe too (apport); what that handler keeps was *not* tried.
- CVSS 4.0, own estimate: AV:L/AC:L/AT:P/PR:L/UI:N/VC:H/VI:N/VA:N/SC:N/SI:N/SA:N.
- **Fix**: end that `catch` with `await Console.Error.WriteLineAsync(…)` and `return 1` instead of `throw` (systemd and Docker restart
  on it alike). For any other crash: `prctl(PR_SET_DUMPABLE, 0)` first thing in `Program` on Linux, in `services/processing` too, and a
  line in `docs/DEPLOYMENT.md` on `core_pattern`. Test: start the host with an address where no database listens; the exit code is 1.

### W4A-03 `apply` after a cut-off `apply` works with no rules in force (medium; corrected by the parent)

- **Cause** (committed version): `stack-egress.sh:157` drops the `-NEW` chains first; after a cut at lines 170–172 they are the only
  ones in force. The header (lines 24–25) promises no moment without rules.
- **Observed**: cut at `-F ODC-EGRESS`, `-X ODC-EGRESS-HOST`, `-E ODC-EGRESS-NEW` or `-E ODC-EGRESS-HOST-NEW`, then `apply`: 3 773 to 4 501
  connections to the machine from each network got through while it built (about 13 s here), and up to 261 to the internet on a
  closed port.
- **Impact**: S11-01 open again for seconds, in the very repair of a failure. Needs a container already taken over.
- **Fix**: finish the interrupted exchange first (`settle`). My version (`egress-5-fix.sh`) and the parent's were both whole after every call.

### W4A-06 `edge` and `egress-forward` have no rule of a way out (low; corrected by the parent)

- **Cause**: `stack-egress.sh:162-166` names five networks. These two only have no address translation (`compose.yaml:809`).
- **Observed** (`egress-forward.sh`): 6 packets of each for a documentation address reached the machine's outer interface with the
  container's address. No answer can come back over the internet, so no connection; one-way datagrams, or a connection
  where the local network routes that range, are possible. The latter was not tried.
- **Fix**: refuse what leaves the bridge (`-i B ! -o B`), never what stays on it, or the proxy loses `web`.

### W4A-07 `check` does not see a rule before its own (low; corrected by the parent)

- **Cause**: `stack-egress.sh:98-99` ask only whether the jump exists. With `-I INPUT 1 -i <edge> -j ACCEPT` the machine was open and
  `check` exited 0. It takes root, so this is a monitor that reassures wrongly, not a way in.
- **Fix**: the jump must be the first rule of its chain.

### W4A-01 The proxy's own 502 and 504 are bare HTML (low)

- **Cause**: `deploy/nginx/odc.conf` answers 429 and 503 in the application's form, but has no `error_page` for 502 and 504.
- **Observed**: with `web` or `auth` away: HTML, no `code`, no `Retry-After`, no HSTS or `nosniff`, also for the API and an upload cut by
  a crash. The 502 is documented (`docs/STACK.md`); its form is not. How the client shows it was not looked at in a browser.
- **Fix**: `error_page 502 504` to a problem JSON (503 `service_unavailable`, `Retry-After: 10`) for `/api/` and to a small page otherwise,
  with the headers of the 429; `proxy_intercept_errors` stays off. Held by `ContainerSamplesTests`.

### W4A-08 Slow headers are cut after 60 s, not 15 s (informational)

- **Observed**: `slow-headers.mjs`: four connections (silent, begun, trickling, without `Host`) all closed at 60.0 s.
- **Cause, likely**: `client_header_timeout 15s` stands in the site's `server` (`odc.conf:183`), while the wait for the first request is
  timed by the default server of the port, which names none. Not proven by a changed configuration.
- **Impact**: small: 300 connections per address. **Fix**: name it at the level of `http`, or in the default server too.

### W4A-05 A document sent again after a lost answer is a second document (informational)

`POST /documents` has no key of its own, unlike a chat message with its `ClientId`. Sent twice, it is saved twice. The case where the
save succeeds and only the answer is lost did not occur in 12 crashes; that it would double follows from the above.
**Fix**, if wanted: an optional `ClientId`, unique per author.

### W4A-04 A crash leaves the reservation of an upload (not a defect)

18 crashes left 18 rows; none counted an hour later and the next upload removes them (`StorageQuota.cs:37,109`). Documented.

## Not tested

- An e-mail under the rules of the firewall: the two people I sent a document to have e-mail switched off (as 131 of the 134
  activated accounts), so none was due and none came. The folder needs no network anyway; a real mail server was not tried.
- Creating an organization, a backup over HTTP: both need a platform administrator, and I may sign in as neither.
- Cut-offs of an import of signed documents, a user import, a profile photo, the sending of a saved document; a crash at a decision was
  covered only for PostgreSQL. A signature: no qualified key.
- The connections of PostgreSQL used up: 200 allowed there, 50 to me.
- A forged SignalR message at the backplane: not sent (S4-F4 accepts what it could do).
- A WebSocket that finishes its handshake and then never reads; a slow download; known devices during a flood of sign-ins.
- `.docx` conversion with `processing` away; imports and signatures with `clamd` away.
- A restart of Docker itself, the unit installed, a real reboot with it.

## Events and corrections

- **07:03 UTC: the WSL machine went down** with a kernel panic ("Fatal machine check", reported to the guest by its host), again at
  07:04:28 with nothing of mine running, and three times before 03:25 UTC; Windows logged exhausted memory at that minute. I was starting two light probes (`mail.sh`, one connection;
  `slow-headers.mjs`, four), nothing heavy. All ten containers came back by themselves, `up -d --wait` exit 0; the firewall was gone, as
  documented, and was applied again. The probes cut off were repeated.
- My first firewall loops ended before the `apply` they watched; the run was stopped and repeated.
- **Too broad a stop of mine** (about 04:43 UTC): ending my own loop I ran a kill of every container of the shared probe image. Whether
  it ended another stream's probe cannot be told any more.
- The first crashes of `cut.sh` came too late to hit anything; repeated with exact times.

## What was left

- **Firewall: applied**, with the rules of the *repository's* corrected script, whose `check` exits 0. The stack's own copy
  (`/root/odc/deploy/stack/stack-egress.sh`) is still the old one: its `check` exits 1 on these rules. Copy the new one there.
- Organization ORG: 67 documents titled "W4A …" of two records clerks (45 approved, 20 drafts, 2 in signing at the last count, and one
  more in signing since), some hundreds of chat messages with small files among five demo accounts, their notifications, audit
  entries and sign-ins. 12 expired rows in `storage_reservations`, removed by the next uploads.
- Backups: `nord-20261228-062431` (whole) and `nord-20261228-062422.tmp` (cut off). The parent's are untouched.
- Removed: my sessions and state in WSL, my containers, network and listener, eleven memory dumps made by my cold starts.
- The network attachment of `web` in `auth-link` was made anew with the same address and names.
