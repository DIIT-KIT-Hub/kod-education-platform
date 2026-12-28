# Security test of 2026-12-28: coverage

What was attacked, by area, and how far. The streams of waves 1–3 worked against the running stack at commit `578be226`, before the
fixes; wave 4, [at the end](#wave-4-after-the-fixes-were-deployed-fault-tolerance-firewall-integrations-live), against the stack rebuilt with them. The
findings and their states are in [findings.md](findings.md), with the full list "Not tested, and why".

## How to read the verdicts

| Verdict | Meaning |
| --- | --- |
| Held | Attacked on the running stack; nothing got through in the cases named |
| Findings | Something got through; the identifiers are named |
| Partly | A part was attacked, the rest only read in code or left out |
| Not tested | Nothing was attacked |

"Read" means that somebody read the code and saw a defence, without trying it. Numbers are those the streams counted;
where none is given,
the stream did not count.

## At a glance

| Area | Streams | Counted | Verdict |
| --- | --- | --- | --- |
| The outside and the proxy | s1 | 46 rows of cases | Held, but for two small findings (S1-01, S1-05) |
| Sign-in and sessions | s1, s2, s2b, s3c | some 65 live cases in s2b | Held; sign-in through a provider or a directory not tested |
| Authorization by role | s6 | 10 824 cells | Held, no mismatch |
| Organizations and guests | s7 | 1 374 + 690 requests, 401 addresses as a guest | Findings (S7-01, S7-02, S7-03), else held |
| Documents and routes | s8 | 21 blocks, 4 held live, 3 more in part | Partly |
| Signatures and their readers | s9, s9b | 20 + about 60 imports | Findings (S9-01, S9-02); honesty of verdicts held; partly |
| Imports, uploads, parsers | s3, s3b, s4, s9 | 102 hostile search terms; the table of s3b | Findings (S3-01, S3B-01, S3B-02); partly |
| The browser client | s10, s3c | 37 pages, 21 + 10 return addresses | Findings (S10-01, S10-04), else held |
| Integrations | s5, s3 | 592 cases in 18 suites | Findings (S5-01, S5-02); outgoing deliveries not tested |
| Services of the stack | s4, s11 | 10 containers, 19 gateways | Findings (S4-F1 with S11-01), else held; partly |
| Supply chain and operations | s11, s4, s10 | 11 blocks, 1 120 commits | Findings (S11-02 to S11-05); mostly read |
| Maintenance mode | s8, s6, s1 | one live window | Held; the proxy's own switch only read |
| The audit trail | s4, s7, s8, s5 | not counted | Partly |

## The outside and the proxy

**Held.** Versions and ciphers of TLS, another or no name in the handshake, odd methods, forged `Host` and `X-Forwarded-*`, folded and
oversized headers, request smuggling (CL.TE, TE.CL, TE.TE, doubled lengths, HTTP/2 downgrade), the limits of requests and bodies, slow
requests, security headers on every kind of answer, the set of addresses open to a stranger, the public check of a printed
copy (a wrong code of any kind gets one and the same 404), open redirects and path traversal.

**Partly.** Smuggling of the CL.0 kind was not excluded. Everything came from one client address. This stream had no
valid public code; s9b opened the public
page of an imported document, and a revoked code was tried by nobody. Port 80 is not published by the stack.

Table: [s1-outside.md](streams/s1-outside.md), "Coverage table". The configuration of nginx:
[s4](streams/s4-infrastructure.md), section 9.

## Sign-in and sessions

| Part | Verdict | Remark |
| --- | --- | --- |
| Password, guessing, known devices | Held | 20 attempts at once: 5 counted and 15 delayed; a known device ends at 10 wrong passwords; no useful difference of time |
| Second factor, recovery codes | Held | The lock and its doubling, the single use of codes, races |
| Pending sign-in | Held | 10 completions at once made one session |
| Passkeys | Held | 13 cases with a software device, most of them forgeries; no real device |
| Enrolment and activation | Held | Races of the enrolment; answers alike for every state of an address |
| Renewal of tokens | Held | Reuse, and the limit of 30 renewals a minute |
| Binding to a device | Held | A software device; no real browser |
| Fresh confirmation of dangerous changes | Held | Also after a real wait of more than ten minutes |
| An administrator's block, reset and end of sessions | Held | S2B-01 was withdrawn |
| Split of web and authentication server | Held | The web process holds no private key; the back channel asks for a certificate |
| Signing out in a browser | Held | s3c, with two tabs |
| OpenID provider, directory | Not tested | Read in code; the administration of providers was tried by s5 |

Tables: [s2](streams/s2-authentication.md), "Coverage" (much of it read) and [s2b](streams/s2b-authentication-live.md),
"Coverage" (live).
Not tried: a change of one's own password racing the end of all sessions.

## Authorization by role

**Held.** 480 addresses under 15 signed-in identities, an anonymous client and an ended session: 10 824 cells judged against the
catalogue of permissions, no mismatch in either direction. A further 39 refusals came from the rules of single objects and were right.
Also held: other methods and shapes of a request, hidden fields, ways to more rights, a head of another unit or organization, the
fresh confirmation, and how soon a withdrawn right stops (a change at once, a read within 3 seconds).

| Module | Cells |
| --- | --- |
| Documents | 6 307 |
| Communication | 1 292 |
| Identity | 918 |
| People | 901 |
| Integrations | 714 |
| Organizations | 425 |
| Notifications | 306 |

The modules add up to 10 863. The difference from 10 824 is 39, the number of refusals by object rules; the stream does
not say so itself.

**Partly.** Changes were tried without the antiforgery token or on an object that does not exist, so the matrix proves the gate and not
every effect. Addresses without a permission of their own, whose rules are in the handler, were "partly reviewed in code", in the
stream's words. The stream left objects to s7, and keys, SCIM and MCP to s5.

Table: [s6-role-matrix.md](streams/s6-role-matrix.md), "Coverage table" and "Result"; every cell is in `scripts/s6/matrix.json`.

## Organizations and guests

**Held.** 1 374 reads across organizations, 690 inside one, 401 addresses once as a guest (30 answered, with one's own or public data),
72 rows of one's own objects, 18 changes of another's document in two states, 15 spellings of an identifier. A hidden object and an
absent one answer alike. Also held: a document corrected after a refusal, a former member's documents and chats, nested
organizations, work across organizations, caches after a right was lost, what an administrator learns of other organizations.

**Findings.** S7-01, S7-02, S7-03, all fixed.

**Partly.** Changes of another organization's appeals, cases, templates and the like with real identifiers were left to
`IsolationMatrixTests`. Nothing that needs a real signature could be tried. A departure delivered late was read in code.

Table: [s7-tenancy-objects.md](streams/s7-tenancy-objects.md), "Coverage" and "Reads by identifier, per kind".

## Documents and routes

This is the area with the largest gaps.

| Block | Verdict |
| --- | --- |
| Routes and decisions: wrong role, stale sending, replay, 8 decisions at once | Held |
| Saved routes; the limit under 40 creations at once | Held |
| Maintenance mode | Held |
| The race of an annex with its main document | Held; the other rules of a package read |
| People and roles; the trail as evidence | Partly; the main cover is s6 and s7 |
| Links, tags, fields, numbers, types; chats, news, requests | Read |
| Substitutes, groups, replacement; conditional stages; deadlines | Not tested (time) |
| Registration; contracts and counterparties; appeals; archive and restore | Not tested (time) |
| Limits of submissions, storage quotas | Not tested (time) |
| Resolutions, acquaintance, annulment, destruction, verification codes | Not tested by s8 (need a qualified key, a part also time); s9b saw the public page of an imported document |

s6 and s7 did ask for the addresses of these blocks: who may reach them held. What is untested is the rules behind them.

Table: [s8-business-logic.md](streams/s8-business-logic.md), "Coverage table".

## Signatures and their readers

**Held.** Altered copies of real signatures (12 samples unaltered as the reference), files signed with invented certificates, bombs and
broken structures, all through the import. No altered or forged file kept a verdict it had no claim to, but for S9-01,
where the signed content
was unchanged. Two forged documents taken into the register are shown as unconfirmed everywhere, the public page too. No
crash and no request to an
address named in a file.

**Findings.** S9-01 (fixed), S9-02 (accepted).

**Partly.** The first pass was small (23 trials, 20 processed) and used no real sample; the second closed most of its
gaps. All real samples use
the national algorithm. Not tried: a signature made on a route, a forged signer beside a genuine national one, a
counter-signature, an impostor of a listed authority, XML signature wrapping, a time-stamp authority of one's own, a full lane.

Tables: [s9](streams/s9-signature-readers.md), "Coverage"; [s9b](streams/s9b-signature-readers-real.md), batteries A to E.

## Imports, uploads and parsers

| Part | Verdict |
| --- | --- |
| Sorting, search, paging, full-text search | Held live on users, documents and the audit log; some 30 other lists read |
| Date filters | Finding S3-01 |
| Files of documents, chats, requests; photos and pictures of news | Held |
| Spreadsheets of people and counterparties | Held |
| Templates of documents | Finding S3B-01, else held |
| Import of signed documents | Finding S3B-02, else held |
| Files given straight to the processing service | Held, 12 probes (s4) |
| PDFs with active content, encryption or bombs; conversion of a hostile .docx; scans of appeals and incoming registration | Not tested by s3b; a PDF with scripts was opened in the browser and held (s3c) |
| Full queues and quotas, an unavailable scanner | Not tested |
| Number templates, tags, field keys, header and log injection | Read |

Tables: [s3](streams/s3-hostile-input.md), "Coverage"; [s3b](streams/s3b-uploads-parsers.md), "Coverage: path × corpus item → answer".

## The browser client

**Held.** 17 pages of an employee and 20 of an administrator in a real Chromium: no violation of the enforced content policy. Stored
markup in chats, news and titles ran nowhere. 21 hostile return addresses through the code and 10 in the browser stayed on the site.
Nothing of value in the browser's storage, no page after signing out, no framing. `pnpm audit` was clean.

**Findings.** S10-01 (shown live in four ways) and S10-04, both fixed.

**Partly.** One browser only. The signing window was not driven with a key. The time of the strict PDF reader and the delivery of
policy reports were not measured.

Tables: [s10](streams/s10-client.md), "Coverage" (read, headers live); [s3c](streams/s3c-browser.md), "Coverage" (live).

## Integrations

592 cases in 18 suites; 559 went as expected and 33 are marked "other", each explained in the stream's appendix. The
sums are ours, made from
that appendix.

| Part | Verdict |
| --- | --- |
| API keys: scopes, surface, revocation, another organization | Held; 443 of 455 addresses are closed to a key |
| MCP | Finding S5-02, else held |
| SCIM: protocol, taking over accounts | Held; no real identity system |
| Webhooks: rules, events, queue, retries, switching off | Finding S5-01, else held |
| Webhooks: delivery to a receiver | Not tested |
| E-mail of notifications, unsubscribing | Held; the digest and the limits not tested |
| Push, Telegram | Only the "off" state |
| Providers and directories | Administration only |
| S3, OpenTelemetry | Not tested |

Table: [s5-integrations.md](streams/s5-integrations.md), "Coverage" and "Appendix: every case".

## The services of the stack

| Service | Verdict |
| --- | --- |
| Containers: accounts, rights, root file system | Held in all ten; AppArmor is off on this host |
| Networks between containers | Held; the way out and to the machine: S4-F1 with S11-01 |
| Database: what the application's role may do | Held: denied attempts at the trail, the keys and the registry's protected columns |
| Broker | Permissions held; abuse from a taken-over container not tried |
| Valkey | Held; publishing into the shared channels is possible (S4-F4) |
| Processing service | Held: certificates, limits, 12 hostile probes |
| Scanner and its signatures | Held: dangerous commands are off |
| Secrets and logs | Held: none found in the logs |

Table: [s4-infrastructure.md](streams/s4-infrastructure.md), "Coverage" and its numbered sections.

## Supply chain and operations

**Held, mostly by reading.** CI, the release pipeline, pinned images and libraries, the operator commands, the format of
the backups. No
vulnerable package was listed. No live secret in 1 120 commits. The refusal to run as root was tried live.

**Findings.** S11-02 to S11-05.

**Not tested.** No backup or restore was made; no release and no CI run was watched; GitHub's settings were not seen;
the system packages of
the images were not compared with advisories one by one.

Table: [s11](streams/s11-supply-chain-operations.md), "Coverage" and "Versions and advisories checked".

## Maintenance mode

**Held** in one short live window: read-only and closed, the reads that go on, the administrator's bypass, a borrowed bypass cookie
refused. s6 checked who may reach its addresses. The proxy's own switch for a stopped cabinet was only read (s1). Automatic end,
background services meanwhile and the operator's command were not tried.

Table: [s8](streams/s8-business-logic.md), row 18.

## The audit trail

**Held.** The trail refuses changes and deletions by the application's role, and its triggers fire even for the owner (s4). A platform
administrator's work in another organization stands in both trails (s7). No key, token or secret was found in three trails (s5).
Commands seen on one page of entries had left theirs, with comments masked (s8).

**Partly.** Nobody broke a chain on purpose to see the alarm, and missing entries were not searched for. The anchors can be deleted by
the web process (S11-02).

## Conformance checks

After the streams two readers compared the cabinet with published standards; they ran nothing against it. Results:
[standards-application.md](standards-application.md) (576 rows) and [standards-operations.md](standards-operations.md) (780 lines).

## Wave 4 (after the fixes were deployed): fault tolerance, firewall, integrations live

Three streams, one after another, since they stop and change the stack itself. The areas above were written before them; where
wave 4 changes a verdict the row here says so.

### Fault tolerance (w4a)

| What was broken | Counted | Verdict |
| --- | --- | --- |
| One service away, each of the nine in turn (stopped, paused, killed, cut off from a network) | 20 failures | Held: the documented 503 with its code and `Retry-After`, cookies kept, back by itself in 3 to 36 s. The proxy's own 502 and 504: W4A-01 |
| Two services away at once | 4 pairs, and both servers behind the proxy's switch | Held: late, nothing lost or doubled |
| PostgreSQL killed during writes | 15 documents, 15 decisions, 40 messages in flight | Held: none missing, none twice, no gap in a chat's numbers |
| The worker killed in the middle of a delivery | 100 messages, 67 left at the crash | Held: delivered exactly once |
| Forged pointers written to the broker with the web process's account | 1 100, each waiting row named ten times | Held: the recipient's count grew by exactly the real messages |
| Rights at the broker and the backplane, with each account | every command of the list | Held |
| Cold starts in wrong orders | 2 orders | Held: `up -d --wait` exit 0 after 57 and 67 s. A process started before the database ended with an abort and a memory dump: W4A-02 |
| Requests cut off in the middle (the server killed during an upload and up to 1.8 s after its last byte) | 24 moments | Held: a row with its file, or neither. A document sent again is a second document: W4A-05 |
| Backups cut off | 3 | Held: the `.tmp` folder stays, no half backup is taken for a whole one |
| Gentle exhaustion from one address (slow headers, slow bodies, idle connections, HTTP/2 streams without a body, unfinished WebSockets, 45 reads and 45 sign-ins at once) | at most 45 connections | Held: another person was answered throughout. Slow headers were cut at 60 s, not 15: W4A-08 |
| The firewall script live: applied, cut off at every step, applied again, checked, removed | 112 calls of `iptables` watched | Findings (W4A-03, W4A-06, W4A-07), corrected and tried again; under the rules the site, a sign-in, a scan, an image, the live connection and an update of the scanner's signatures work |
| The audit trails after all crashes | `audit-verify --all`: 20 915 links | Held: whole |
| Secrets in the output of ten containers and the log files | about 490 000 lines against the stack's 61 secret lines | Held: none |

This answers three rows of "Not tested" above: the firewall after `apply`, a forged pointer and the broker's rights from inside, and
a backup that is cut off. Not reached by it: creating an organization or a backup over HTTP (a platform administrator's), cut-offs of
imports and signatures, PostgreSQL's connections used up, a WebSocket that never reads, a restart of Docker with the unit installed.
Table: [w4a-resilience.md](streams/w4a-resilience.md).

### The fixes tried again, and the webhooks delivered (w4b)

Cut short: the host ran out of memory (findings.md, "Wave 4"). What it finished:

| What | Verdict |
| --- | --- |
| S3-01, S5-01 (webhooks and API keys raced), S5-02 on the rebuilt stack | Held |
| The API key surface: one closed address of each family | Held: 403 `api_key_not_allowed`, no cookie |
| MCP: every tool, the limits of a batch and of a minute | Held |
| A webhook delivered to a receiver beside the stack | Not possible by design (public address, public certificate, the firewall); the channel was read in the deployed code |
| The other fixes on the stack | Seen deployed or not repeated: the table "The fixes, tried again on the stack" of findings.md |
| SCIM, unsubscribe, push and Telegram off, on the new build | Not tested (held in wave 2 on the earlier build) |

Table: [w4b-recheck-integrations.md](streams/w4b-recheck-integrations.md).

### A directory, an OpenID provider and an S3 store beside the stack (w4c)

**Not run**, put off by the owner when the host ran out of memory. The sign-in through a directory and through an OpenID provider and
the S3 store stay as the areas above say: read in code and held by the repository's tests with fakes.
