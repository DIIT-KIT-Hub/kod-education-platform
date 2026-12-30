# Security test of 2026-12-28: findings

Every finding of the streams, with its state after the fixes. The fifteen streams of waves 1–3 attacked the running stack at commit
`578be226`; their fixes are in commit `c152d4f9`. Wave 4 ran against the rebuilt stack and has a section of its own, [below](#wave-4-on-the-rebuilt-stack);
its fixes are in commit `d0ef4da9`. What was attacked, and with what result, is in [coverage.md](coverage.md); the
summary for the owner is [the report](../2026-12-28-security-test.md) (in Ukrainian). The scripts that the streams name as `scripts/…` are no
longer in the working tree; they are in the history: `git show 1ab61c8a:docs/reviews/2026-12-28-security-test/scripts/`.

**How far a fix is proven.** Every fix of waves 1–3 was first tried by unit tests, integration tests of the touched classes and
client tests, not on the stack: the stack still ran `578be226` while those streams worked. Wave 4 repeated the attacks on the
deployed fixes; what it saw is in the table "The fixes, tried again on the stack" of its section. The tables of waves 1–3 below are
left as they were written, so a state "not yet tried on the stack" there is answered in that table.

## How to read the tables

- **Severity** is the one the stream gave. The parent session changed no severity, only verdicts. "—" means the stream gave none
  (a suspicion or a note).
- **State**: *Fixed in c152d4f9*; *Withdrawn (false positive)*; *Accepted residual*; *Recommendation for the owner*; *Open* (nobody
  has decided or changed anything).
- One row may name two identifiers: two streams met the same thing.
- **Identifiers are those of the streams.** The commit message and the parent session's notes call the audit log's day filter "S1-01";
  in the streams that is S3-01, and S1-01 is nginx's version. S6-01 and S6-02 are the parent session's names for two notes the
  stream left unnumbered; the order of the stream is assumed.

## Totals

| Severity | Fixed | Accepted | Withdrawn | All |
| --- | --- | --- | --- | --- |
| Critical, High | 0 | 0 | 0 | 0 |
| Medium | 1 | 0 | 0 | 1 |
| Low | 11 | 3 | 0 | 14 |
| Low/Info | 2 | 3 | 0 | 5 |
| Info | 3 | 7 | 1 | 11 |
| — | 3 | 4 | 1 | 8 |
| **All** | **20** | **17** | **2** | **39** |

The observations the streams did not call findings are in a table of their own below and are not counted here.

## All findings

| Id | Title | Severity | Stream | Where | State |
| --- | --- | --- | --- | --- | --- |
| S4-F1, S11-01 | The outgoing firewall was not in force; even applied, its script left the machine itself reachable from the internal networks | Medium (S4), Low (S11) | [s4](streams/s4-infrastructure.md), [s11](streams/s11-supply-chain-operations.md) | `deploy/stack/stack-egress.sh` | Fixed in c152d4f9: `close_host`, rules swapped in one step, `check`, `odc-stack-egress.service`; `StackSamplesTests`. Not yet tried on the stack |
| S3-01 | The audit log answers 500 to the first and the last day of the calendar | Low | [s3](streams/s3-hostile-input.md) | `ListAuditEntriesHandler`, `KyivTime` | Fixed in c152d4f9: `KyivTime.StartOfDay`, `StartOfNextDay`; `KyivTimeTests`, `RoleAndAuditTests` |
| S3B-01 | A .docx template with a DTD in its text answers 500 | Low | [s3b](streams/s3b-uploads-parsers.md) | `DocxPackage.ReadXml` | Fixed in c152d4f9: `DocxPackage`; `DocumentTemplateTests` |
| S3B-02 | An import whose item names no counterparty answers 500 (breaks the ordinary import) | Low | [s3b](streams/s3b-uploads-parsers.md) | `ImportItemInputDto` | Fixed in c152d4f9: `ImportItemInputDto`, `ImportDocumentsFormDto`; `DocumentImportTests` (integration) |
| S4-F3 | The images carry shells, package managers and setuid programs | Low | [s4](streams/s4-infrastructure.md) | both Dockerfiles | Accepted residual |
| S5-01 | Parallel requests pass the limit "at most N" (shown with webhooks) | Low | [s5](streams/s5-integrations.md) | `CreateWebhookHandler` and the other counted limits | Fixed in c152d4f9: `CountLimits.LockAsync`; `CountLimitsTests`, `WebhookTests` and the slices' tests |
| S5-02 | An MCP batch counts as one request against the limit | Low | [s5](streams/s5-integrations.md) | `McpServer`, `IntegrationsModule` | Fixed in c152d4f9: `McpLimits`; `McpServerTests`, `McpAddressTests` |
| S7-01 | A guest begins a chat with any employee whose identifier they know | Low | [s7](streams/s7-tenancy-objects.md) | `OpenDirectChatHandler` | Fixed in c152d4f9: `OpenDirectChatHandler`; `ChatTests`, `CrossOrganizationTests`, `dialogs.test.tsx` |
| S7-02 | A former employee let in again as a guest reads the notifications of their time as an employee | Low | [s7](streams/s7-tenancy-objects.md) | module Notifications | Fixed in c152d4f9: `NotificationOffboarding`; `NotificationTests` |
| S9-01 | Bytes after a CMS signature are accepted and make it "another" file | Low | [s9](streams/s9-signature-readers.md), confirmed in [s9b](streams/s9b-signature-readers-real.md) | `DocumentSignatureVerifier.Decode` | Fixed in c152d4f9: `Decode`; `DocumentSignatureVerifierTests`, `DocumentImportTests` |
| S10-01, S3C-01 | A link from another site begins a chat and can let a person of another organization in | Low | [s10](streams/s10-client.md), [s3c](streams/s3c-browser.md) | `ChatsPage.tsx` | Fixed in c152d4f9: `shared/lib/startChat.ts`, `ChatsPage`, `UnitPage`; `ChatsPage.test.tsx`, `structure.test.tsx` |
| S11-02 | The processes that face the network can delete the backups and the anchors of the audit chain | Low | [s11](streams/s11-supply-chain-operations.md) | `deploy/stack/compose.yaml` | Accepted residual, for now |
| S11-03 | The stack's updates have no verified origin and may keep old system packages | Low | [s11](streams/s11-supply-chain-operations.md) | `docs/STACK.md`, both Dockerfiles | Accepted residual; the guide corrected in c152d4f9 |
| S11-04 | A production start says nothing of demo accounts | Low | [s11](streams/s11-supply-chain-operations.md) | start of the host | Fixed in c152d4f9: a warning, `DatabaseInitializer.ReportDemoAccountsAsync`. No test of the warning was found |
| S11-05 | The mail folder is accepted silently in Production | Low | [s11](streams/s11-supply-chain-operations.md) | `SmtpEmailSender` | Fixed in c152d4f9: a warning, and a folder of the service's account alone. No test of either was found |
| S1-01 | nginx's version on the answers of the default server | Low/Info | [s1](streams/s1-outside.md) | `deploy/nginx/odc.conf` | Fixed in c152d4f9: `server_tokens off` for every server; `ContainerSamplesTests` |
| S4-F2 | The database's socket is open to every local account, and `pg_hba` admits every address | Low/Info | [s4](streams/s4-infrastructure.md) | the stack's PostgreSQL | Accepted residual, by design; pinned in c152d4f9 by `StackSamplesTests.The_database_listens_on_its_socket_alone` |
| S4-F4 | The three processes share one scope of the live channels in Valkey | Low/Info | [s4](streams/s4-infrastructure.md) | the ACL of Valkey | Accepted residual |
| S9-02 | An archive of some 300 KB holds an import for 18 seconds | Low/Info | [s9](streams/s9-signature-readers.md) | the malware scan before the import | Accepted residual |
| S10-04, S3C-02 | A file's name keeps marks that turn the text's direction | Info (S10), Info/Low (S3C) | [s10](streams/s10-client.md), [s3c](streams/s3c-browser.md) | `StoredFile`, `ChatAttachment`, `TicketAttachment` | Fixed in c152d4f9: `Guard.FileName`; `GuardTests` |
| S1-05 | The proxy's 429 carries the type of the file asked for | Info | [s1](streams/s1-outside.md) | `deploy/nginx/odc.conf` | Fixed in c152d4f9: `types { }`; `ContainerSamplesTests` |
| S2-I1 | A refresh token replayed within 10 seconds is not taken for a reuse | Info | [s2](streams/s2-authentication.md) | `RefreshTokenStore` | Accepted residual (documented before) |
| S2-I2 | A read may still be answered for some 5 seconds after a sign-in ended | Info | [s2](streams/s2-authentication.md) | `SignInStandings` | Accepted residual (documented before) |
| S2-I3 | A read is possible for the access token's 5 minutes after the end | Info | [s2](streams/s2-authentication.md) | `JwtAuthenticationHandler` | Accepted residual, only as far as S2-I2: the stream's reading was corrected |
| S2B-01 | `/auth/context` answers 200 after the sign-in ended | Info | [s2b](streams/s2b-authentication-live.md) | `JwtAuthenticationHandler` | Withdrawn (false positive) |
| S4, no number | Taking over `web`, `auth` or `worker` yields the Data Protection key | Info | [s4](streams/s4-infrastructure.md) | the stack's secrets | Accepted residual (documented before, `docs/STACK.md`) |
| S7-03 | "Is typing" is still sent after the right to chats was taken away | Info | [s7](streams/s7-tenancy-objects.md) | `LiveHub`, `GetChatMemberIdsHandler` | Fixed in c152d4f9: `GetChatMemberIdsHandler`; `ChatAudienceTests` |
| S10-02 | The HTML of chats and news has no second barrier in the browser | Info | [s10](streams/s10-client.md) | `MessageItem.tsx`, `ArticleBody.tsx` | Accepted residual |
| S10-03 | A picture of huge dimensions is given to the browser's decoder | Info (suspicion) | [s10](streams/s10-client.md), tried in [s3c](streams/s3c-browser.md) | `FilePreview.tsx` | Fixed in c152d4f9: `imagePixels`, `maxImagePixels`; `fileContent.test.ts`, `FilePreviewDialog.test.tsx` |
| S10-05 | Three small observations of the client | Info | [s10](streams/s10-client.md) | see below | Accepted residual |
| S10-06 | The strict PDF reader works on the page's own thread, for 3 seconds at most | Info (suspicion) | [s10](streams/s10-client.md) | `readsAlike` | Accepted residual; never measured |
| S3-02 | A long run of separators could cost an export its answer | — (suspicion) | [s3](streams/s3-hostile-input.md) | `RegisterSheet`, `UserSpreadsheet` | Fixed in c152d4f9: `SpreadsheetText`; `SpreadsheetTextTests` |
| S3b, no number | The shared texts of a workbook are read whole before any budget | — (suspicion) | [s3b](streams/s3b-uploads-parsers.md) | `WorkbookReader` | Fixed in c152d4f9: `MaxSharedStrings`; `WorkbookReaderTests` |
| S5-S1 | The limit of SCIM connections could be passed by two managers at once | — (suspicion) | [s5](streams/s5-integrations.md) | `ScimIssuing` | Withdrawn (false positive) |
| S6-01 | Unknown fields of a JSON body are ignored, not refused | — (note) | [s6](streams/s6-role-matrix.md) | the API's JSON settings | Accepted residual, by design |
| S6-02 | The list of roles shows also those the reader may not hand out | — (note) | [s6](streams/s6-role-matrix.md) | `GET /api/v1/users/roles` | Accepted residual, by design |
| S8-SUSP-01 | Three commands answered 500 in the log | — (suspicion) | [s8](streams/s8-business-logic.md) | audit log, templates, import | Fixed in c152d4f9 as S3-01, S3B-01 and S3B-02 |
| S9, no number | The same signature packed anew is imported as another document | — (reasoning) | [s9](streams/s9-signature-readers.md) | `SignedDocumentImporter` | Accepted residual |
| No number | The daily cap of invitations to external signers under parallel requests | — | the parent session's notes; no stream reports it | external invitations | Accepted residual |

## Fixed

**S4-F1 and S11-01, the firewall of the stack.** Observed: no rule of `stack-egress.sh` existed on the host, so nothing narrowed the
containers' ways out; and in 19 of 19 cases a container reached the machine at the gateway of its network. Root cause: the script
was a step by hand that a restart undid, and it closed the machine only to the five networks that lead out. Changed: every network
of the project is closed to the machine; new rules are built beside the old ones and swapped in; `check` tells a monitor when they
are missing; a systemd unit applies them after Docker starts. What remains: the rules live outside the cabinet, so only the
operator's monitor sees that they are gone, and containers Docker starts by itself run a moment without them. The state after
`apply` was never tested by a stream.

**S3-01, the audit log's days.** `From=0001-01-01` and `To=9999-12-31` answered 500. The midnight of those days in Kyiv lies
outside the calendar in UTC. `KyivTime` now gives the earliest or the latest moment there is.

**S3B-01, the template.** A DTD in `word/document.xml` was refused by the XML reader as it should be, but outside the place that turns
the refusal into an answer. The entity was never resolved and nothing was stored. The same refusal now covers every part.

**S3B-02, the import.** Eleven of eleven requests that described a file without counterparties answered 500, because the form left
the list `null`. By reading, the cabinet's own page sends this shape, so the ordinary import was broken. The contract now turns a
missing list into an empty one, for items, fields, tags and counterparties.

**S3-02 and the shared texts, two suspicions closed without a proof.** The regular expression that neutralizes formulas could take
time that grows with the square of a run of separators; one linear pass replaced it. The table of shared texts of a workbook
now counts against the characters, the number (2 million) and the deadline from its first entry.

**S5-01, limits under parallel requests.** With 9 webhooks of 10, five creations at once left 12, 10, 14 and 14 in four bursts. The
handler counted and then inserted with no lock. Every such limit is now counted under an advisory lock of its owner, inside the
transaction that saves. The lock covers webhooks, API keys, document types, templates, letterheads, saved routes, journals, links,
resolutions, groups of signers, cases and topics of appeals. API keys were not affected before.

**S5-02, the MCP batch.** 400 calls fitted into 40 requests within 42.5 seconds against a limit of 120 a minute. A batch
now takes as many
places as it has messages, and one with no room left is refused whole.

**S7-01, a guest and the direct chat.** The person picker limited a guest to the people of their chats, the command did
not. A guest who
knew an identifier learnt a name and a post and could write. Now the person must share a chat with the guest or be named by the
whole e-mail address beside the identifier.

**S7-02, old notifications.** Leaving an organization closed the documents and the chats but left the notifications,
with titles and the text
of a message. A reaction to the departure now deletes them up to the moment of leaving. Those about the platform (support, news) stay.

**S7-03, the typing signal.** The live connection keeps the rights it was opened with, so the signal went out until the
connection ended.
The server now asks who hears of the chat, and a caller who does not reaches nobody. No message ever reached the person.

**S9-01, bytes after a signature.** The library reads the first object of a CMS file and ignores the rest, so a copy with a tail had
another digest and passed as a new file. A file must now end with its one object. 60 real CMS samples were checked: none has a tail.
That two copies make two documents was read from the code, not carried out.

**S10-01 and S3C-01, a chat by a link.** The page began the chat as it opened. In a real browser a link, a redirect, a form and
`window.open` each did it, and a person of FUND became a guest of ORG. The page now opens an existing chat and asks for a press
before a new one; a press inside the cabinet is told by a mark of the history that a link cannot carry.

**S10-04 and S3C-02, names of files.** A name with U+202E was shown with another ending; the file itself kept its true type and
extension. Names now lose such marks, control characters and paths before they are kept.

**S10-03, a huge picture.** Chromium refused a picture of 30 000 × 30 000 pixels by itself (stream s3c), so no harm was shown. The
preview now reads the size from the header and shows no picture above 50 million pixels, whatever the browser.

**S11-04 and S11-05, settings of a trial.** The stack ran as production with demo accounts and a mail folder, and nothing said so. Each
start outside development now warns of both. It is a warning and no refusal, since a trial needs both; the stream had asked for a
degraded readiness too. A mail folder the cabinet creates belongs to its account alone.

**S1-01 and S1-05, the proxy.** The version was hidden only in the cabinet's own servers, not in the default one. The refusal by the
limit kept the type of the extension. Both are corrected in `odc.conf`.

**S8-SUSP-01.** The stream saw 500s of three commands in the log and did not look at their traces. They are the three commands of
S3-01, S3B-01 and S3B-02. The match is by the names of the commands; the traces were not compared.

## Withdrawn (false positives)

**S2B-01.** The stream saw 200 from `/api/v1/auth/context` after an administrator ended the sign-in, and looked at the
status only. That
address answers 200 to anybody, with `user: null` for nobody. `scripts/main/standing.mjs` shows it: a
sign-in ended by another one of the same person gets the answer with nobody in it at once, while `/api/v1/profile` is 401.
`JwtAuthenticationHandler.AcceptAsync` asks whether the sign-in stands for every address that reads the cookies.

**S5-S1.** The stream saw only the lock of the person's account. `ScimIssuing.ChangeAsync` takes a lock of the organization before it
counts. A race test now holds it:
`ScimConnectionSliceTests.Connections_two_managers_make_at_the_same_moment_never_pass_the_limit_together`.

## Accepted residuals

- **S4-F3, tools in the images.** A read-only root, no capabilities, `no-new-privileges`, an account without rights and the firewall
  stand against their use. A base without them is a recommendation.
- **S11-02, backups and anchors.** `web` and `auth` write archives and anchors there today. The copy off the machine, into storage
  that only adds, is therefore a required step of `docs/STACK.md`. Leaving those writes to the worker belongs to the
  next phases of ADR 0010.
- **S11-03, updates of the stack.** The guide now asks for a release tag and `docker compose build --pull --no-cache`. Images attested
  by the release workflow remain a recommendation.
- **S4-F2, the database's socket.** The volume of the socket is mounted by the cabinet's containers alone, a password (SCRAM) is still
  asked, and the server has no network listener. A test now holds the password and the missing listener. The stream wrote that no
  other container reaches the socket; `compose.yaml` mounts its volume into the cabinet's containers, so that reading is
  corrected here.
- **S4-F4, the live channels.** Each of the three processes must publish and subscribe. A forged live message changes nothing on the
  server. The stream proved that a message can be published, not that a browser would take it.
- **S9-02, the slow archive.** Measured once: 18.2 seconds. That the scanner spent them is an inference. Bounded by the scanner's own
  limit of 30 seconds, the cabinet's deadline for the scan and 20 imports an hour per person. The scan must stay before the file is
  read or stored.
- **The same signature packed anew.** Duplicates are found by the digest of the file. The check of a possible duplicate compares the
  values people entered and warns.
- **S2-I1, S2-I2.** Chosen deliberately: the first for parallel requests of one browser, the second for the load of the
  database: there a
  change is refused at once and only a read may lag.
- **S2-I3.** The stream wrote that reads go on for the token's five minutes. The later live pass and the proof under S2B-01 show that
  every read asks whether the sign-in stands, at most 5 seconds late. Nothing beyond S2-I2 remains.
- **The Data Protection key.** Whoever runs code in one of the three processes reads what the cabinet encrypts.
  `docs/STACK.md` says so.
- **S10-02.** The server's allow-list and the content security policy stand before it; Trusted Types are only reported (a
  recommendation below).
- **S10-05.** Opening a notification's address marks one's own notification read; `/.git/config` answers with the client's page, no
  repository; a link's text may differ from its target.
- **S10-06.** At most 3 seconds of the reader's own page.
- **S6-01, S6-02.** No contract tried let an extra field change anything; names of roles are no secret inside an organization, and the
  server decides who may hand one out. The stream suggests refusing unknown fields as a hardening.
- **Invitations.** Accepted by the parent session; its notes give no measurement.

## Openings of the standards checks that were acted on

The two conformance checks have lists of their own ([application](standards-application.md), "Openings in order of importance";
[operations](standards-operations.md), section 11). These were changed in the same commit; those that repeat a finding
above are left out.

| Opening | What changed | State |
| --- | --- | --- |
| R1, R9 (application 5) | Each start outside development warns that no backups are scheduled and that uploads are not scanned | Fixed in c152d4f9 as a warning; the restore exercise is for the owner. No test of the warnings was found |
| R8 (application 12, in part) | Each start outside development warns when its clock and the database's differ by more than 5 seconds; the guide asks for synchronized clocks | Fixed in c152d4f9. No test of the warning was found |
| R15 | Five texts no longer call a signature made with a file key qualified | Fixed in c152d4f9 |
| R18 | PostgreSQL of the stack logs connections and disconnections with a line prefix. `log_statement` stays off, since it would keep the passwords of roles | Fixed in c152d4f9, in part by decision |
| Application 19 | The answers the proxy makes itself carry HSTS | Fixed in c152d4f9: `ContainerSamplesTests`. Its other parts (a CSP there, port 80) are open |
| Application 23 | An identity token of a provider with any audience beside the cabinet is refused | Fixed in c152d4f9: `SsoTokens`; `SsoTokenTests` |
| Application 9, R28 | No absolute ceiling of failed attempts | Accepted residual, in the threat model |

## Observations that are no findings

| Stream | Observation | State |
| --- | --- | --- |
| s4 | Whoever holds the password of the application's database account can write a role's right or an API key straight into the master; organizations' data stay out of reach | Open: inherent in the design, and that password must be taken first |
| s5, 1 | Two addresses of the structure stood in the reach of API keys though no key could use them | Fixed in c152d4f9: `ApiKeySurface`; `ApiKeySurfaceTests` |
| s5, 2 | A page past the end answers the last page again | Documented in c152d4f9, `docs/INTEGRATIONS.md` |
| s5, 3 | SCIM answers 200 to a change of a password or roles and ignores it | Documented in c152d4f9, `docs/INTEGRATIONS.md` |
| s5, 4 | The name of an API key may hold U+202E; only its owner sets it | Open |
| s5, 5 | An encoded line break in a webhook's address is accepted; no header is split | Open |
| s5, 6 | A delivery still waiting may be "retried" | Open |
| s5, 7 | A link that stops e-mails works for 90 days, any number of times | Open |
| s5, 8 | The subject of an e-mail holds the document's title | As documented |
| s5, 9 | A webhook to a name that does not resolve was reported as a timeout | Fixed in c152d4f9: `WebhookConnection`; `WebhookClientTests` |
| s5, 10 | A title written as an instruction reaches an AI assistant unchanged | As documented |
| s5, 11 | A demo webhook had 24 failures in a row | Demo data, nothing to do |
| s7 | A guest taken off a route keeps the notification with the number and title | Recommendation for the owner: decide whether a title counts as content |
| s7 | An employee may put a person of another organization on a route by identifier alone | By design |
| s7 | The switcher calls an administrator admitted elsewhere a guest | Open |
| s3b | HEIC and GIF attachments keep their hidden data, the place included | Recommendation for the owner (application 15, R32) |
| s3b | A second file in one field of the form is dropped without a word | Open |
| s3b | Clean verdicts for the test string inside an XLSX and deep in a ZIP; the reason was not checked | Open |
| s9b, OBS-1 | An ASiC container without its `mimetype` entry is accepted; no verdict changes | Open |
| s9b, OBS-2 | A lone enveloped XAdES file cannot be imported | Open: confirm the intent |
| s9b, OBS-3 | The name in an untrusted certificate is shown, with the warning beside it | Open |
| s11 | `remove` followed by a failure left the firewall without rules | Fixed in c152d4f9 with S4-F1 |
| s11 | `CODEOWNERS` misses package and hosting files | Open (R22) |
| s11 | Dependabot does not watch the NuGet packages of `services/processing` | Recommendation for the owner (R5) |
| s11 | The ClamAV sample of `docs/DEPLOYMENT.md` uses a mutable tag | Open |
| s11 | A mistyped option of an operator command is not reported | Open |
| s11 | Pruning trusts the date of a manifest whose seal it does not check | Open; whoever can write there can delete anyway |
| s11 | The web image carries development settings and symbols | Recommendation for the owner (application 11) |
| s11 | An old password of a local database lies in the git history | Recommendation for the owner: make sure it is used nowhere |
| s11 | `.gitignore` misses two patterns; `tools/SampleSigner` has no lock file | Open |
| s11 | Internal certificates end on 2028-01-27 and most are not watched | Open (R21) |

## Wave 4, on the rebuilt stack

After the fixes of waves 1–3 the images were built again from the branch and three more streams ran, one after another, since
they stop and change the stack itself: **w4a** (fault tolerance and the firewall script live), **w4b** (every fix tried again, the
webhooks delivered to a receiver) and **w4c** (the integrations that need a companion server: a directory, an OpenID provider, an
S3 store). Their totals are apart from the table at the top.

**How far wave 4 got.** w4a finished. w4b was cut short and w4c never started: the Windows host ran out of memory (a program of
the owner's, not of the test, held 17 GB of its 32 GB of commit) and ended the whole WSL machine some ten times that day, at last every
five minutes, until no shell could start. The owner then put the rest off and had the stack removed with its data. What w4b had
finished by then stands below; everything else is named as not repeated.

### Findings of the resilience stream (w4a)

Nothing committed was lost or written twice in any failure, and neither the site nor the scanner failed open
([the stream's report](streams/w4a-resilience.md)). What it did find:

| Id | Title | Severity | Where | State |
| --- | --- | --- | --- | --- |
| W4A-02 | A start that fails leaves the memory of the process, with its secrets, in a file | Medium | `src/ODC.Web/Program.cs`, both hosts | Fixed in d0ef4da9: the failure is logged and the start returns 1; `MemoryDumps` (`PR_SET_DUMPABLE`) first thing in both hosts; `StartRefusalTests`, `MemoryDumpsTests`; `docs/DEPLOYMENT.md` |
| W4A-03 | A firewall `apply` after one that was cut off builds its rules with none in force | Medium | `deploy/stack/stack-egress.sh` | Fixed in d0ef4da9: `settle` finishes the interrupted exchange first; `StackSamplesTests`; tried live by the stream, whole after every call |
| W4A-06 | Two networks that are not internal had no rule of a way out | Low | `deploy/stack/stack-egress.sh` | Fixed in d0ef4da9: `close_others` refuses whatever leaves such a bridge; tried live |
| W4A-07 | The firewall's `check` does not see a rule put before the stack's | Low | `deploy/stack/stack-egress.sh` | Fixed in d0ef4da9: the jump must be the first rule of its chain (`leads`); tried live for `INPUT` |
| W4A-01 | The proxy's own 502 and 504 are bare HTML without the security headers | Low | `deploy/nginx/odc.conf` | Fixed in d0ef4da9: 503 `unavailable` with `Retry-After: 15`, a page for a person and the problem for a program; `ContainerSamplesTests` |
| W4A-08 | A connection that sends no request is kept 60 s, not the 15 s the sample names | Info | `deploy/nginx/odc.conf` | Fixed in d0ef4da9: the timeout stands in the default servers too, which time a connection's first request; `ContainerSamplesTests` |
| W4A-05 | A document sent again after a lost answer is a second document | Info | `POST /documents` | Recommendation for the owner: an optional `ClientId`, unique per author, as chat messages have |
| W4A-04 | A crash leaves the reservation of an upload for up to an hour | — | `StorageQuota` | No defect: documented, removed by the next upload |

**W4A-02 in detail.** The start logged its failure and threw it on. An exception nobody handles aborts the process, and an abort
asks the kernel for a dump of its memory; the limits of the container and of the unit (`core: 0`, `LimitCORE=0`) do not stop a
kernel whose `core_pattern` is a pipe. Eleven starts without a database left eleven files of 151 MB outside the state folder; two
were counted, never read: 13 `Password=` with a value and private keys in each. Proven for WSL; what an Ubuntu server's handler
keeps was not tried. Changed: a failed start is a fatal line and exit code 1, which systemd and Docker repeat alike, and the
cabinet's processes and the processing service tell Linux first thing not to dump them (`ODC_ALLOW_MEMORY_DUMPS=true` is the
operator's way to a dump of a crash that must be studied). The stream deleted the eleven files.

**W4A-03, 06, 07 in detail.** The script built its new rules beside the old ones, as S4-F1 asked, but began by dropping whatever
`-NEW` chains it found: after an `apply` cut off between the two renames those were the only rules in force, and the next
`apply` — the very repair — worked for some 13 seconds with none (3 773 to 4 501 connections to the machine got through from each
network). Two networks that are not internal (`edge`, and the one that only publishes a port) were named by no rule, and `check`
answered 0 while a foreign `ACCEPT` stood before the stack's jump. All three were corrected while the stream ran and tried by it.

### The fixes, tried again on the stack

"Held" means the stream's own reproduction was repeated against the rebuilt stack and the fix stood. "Seen deployed" means that the
parent session saw the fix in the running stack without repeating the attack. "Not repeated" means only the tests named in the
tables above hold it.

| Finding | On the stack | Observed |
| --- | --- | --- |
| S3-01 the audit log's days | Held | `From=0001-01-01&To=9999-12-31`, each end alone, and per trail: 200 with entries; an inverted range 200 with none. Formerly 500 |
| S5-01 "at most N" under parallel requests | Held for the two raced | Webhooks: 9 there, 20 at once, 1 created and 19 refused, 10 in the end. API keys: the same, 19 refused with `api_key_limit`, 10 active in the database. The other limits (saved routes, types, links and the rest) were not raced on the stack: `CountLimitsTests` and the slices' tests hold them |
| S5-02 MCP batches | Held | A batch of 11 is 400; 11 batches of 10 pass; the 12th is refused whole with 429 and `Retry-After` |
| S5, a webhook's connection | Read, not tried | No proxy, no redirect, no cookie; every new connection goes through `PublicAddresses.ConnectAsync`, and one that is open is used again for five minutes at most (`PooledConnectionLifetime`): it stays the socket to the address that was checked when it was opened. No delivery was seen on the stack |
| S1-01, S1-05, App #19 the proxy's own answers | Seen deployed | On the build of `e821a766`: no version, the 429 as problem JSON with `Retry-After` and HSTS |
| R18 PostgreSQL logs connections | Seen deployed | Connection and disconnection lines with the prefix, on the build of `e821a766` |
| R1, R8 which process warns | Seen deployed | On the build of `e821a766` the processes that take no files warned of a missing scan too; `d0ef4da9` leaves that to the process that takes them (`MissingProtectionsTests`), not seen again |
| S4-F1, S11-01, W4A-03, 06, 07 the firewall | Held | Tried by w4a with the corrected script; on the rebuilt stack `apply` and `check` (exit 0) with the stack's own copy, the site and the auth context answering under the rules |
| W4A-02 no memory dump | Seen deployed, in part | The main processes of `web`, `worker` and `auth` are not dumpable (their `/proc` files belong to root); no new dump had appeared in the host's folder when it was last listed, after the rebuilt stack started. The exit code 1 of a start without a database is held by `StartRefusalTests` on Windows; the cold start on the stack was not repeated, nor the processing service's flag read (its first process is the container's init) |
| W4A-01 the proxy's 503 | Seen deployed, not triggered | The running proxy accepted the configuration (`nginx -t` at its start) and holds the new locations; no service was stopped to see the answer |
| W4A-08 the header timeout | Seen deployed, not timed | The running proxy names the timeout in its three servers |
| S7-02, S7-03 | Not repeated | Both need a position or a permission taken from a person, which the stream might not do |
| S3B-01, S3B-02, the workbook's shared strings, S7-01, S9-01, S10-04 | Not repeated | The scripts are written (`scripts/w4b`); the uploads need the scanner, whose start was what ended the machine twice |
| S10-01 with S3C-01, S10-03 | Not repeated | Need the browser container, the heaviest of all |
| S11-04, S11-05, R9 the other warnings of a start | Not repeated | |

So for the rows "not repeated" the proof is what it was before wave 4: the unit, integration and client tests named with each fix.

### The integrations live

**No new finding.** What w4b reached ([its report](streams/w4b-recheck-integrations.md)):

- **API keys**: a key of the scopes `mcp.read` and `documents.view` was refused with 403 `api_key_not_allowed`, and without any
  cookie set, at one address of each closed family (the audit log, users, the export of users, the keys themselves, news, chats,
  requests, a document's comments); the register answered.
- **MCP**: `initialize`, the list of tools (the saved routes hidden from a key without `documents.create`) and every tool once.
- **Webhooks**: no delivery was received and nothing of the channel was tried live. A receiver beside the stack is refused by
  the first rule alone: the connection goes only to a public address, and every address inside the stack is private. Whether
  the worker would also refuse its certificate (the system's authorities, or the stack's own) and what the firewall adds was
  not settled, nor was a network with public-range addresses tried. Read in the code instead: no redirect followed, no cookie
  kept, at most 4 KB of an answer read and only its status kept, one deadline of 10 s, 410 switching the webhook off at once
  and 50 failures in a row later, the signature over the time and the body, the connected address being the checked one (so a
  name that answers a public address first and a private one next gains nothing).
- **An observation, not proven a defect**: a round of the deliveries visits four organizations at once and waits for all of
  them before the next round, and one organization's batch of slow receivers can take some 40 s (20 deliveries, 10 s each).
  The others are served in the same round; what is delayed is the start of the next one. Bounded, and by design
  (`WebhookDeliveryService.Parallelism`), but never measured.
- **Not reached**: the delivery pipeline against a public name, the test delivery, who may see deliveries and secrets; SCIM, the
  one-click unsubscribe and the off state of push and Telegram on the new build (all three held in wave 2, on the earlier build).

**w4c was not run**: the sign-in through a directory (OpenLDAP) and through an OpenID provider (Keycloak) and the S3 store
(versitygw). Its task is written out and can be given to a stream as it is; it needs a machine with memory to spare, since the
identity provider alone takes most of a gigabyte. Until then these three stand as in "Not tested, and why": read in code, held by
the repository's tests with their fakes (`FakeIdentityProvider`, `FakeDirectory`, `FakeObjectStorage`), and run once beside the
stack by the live test of 2026-12-26 without an attacker.

### What became of the stack

The streams left test data in it: extra administrator positions for six demo accounts, four swapped roles, documents, chats, keys
and two blocked accounts. None of it was put back one by one: after the test the owner had the stack's containers and volumes
removed, the data, the backups and the mail folder with them. A new stack starts from the seeding tool.

### Events of the environment

- The WSL machine was ended by Windows some ten times (03:17, 03:19, 03:24, 07:03, 07:04, 08:08, 08:24 and then about every five
  minutes; UTC). Each time the containers came back by their restart policy and the firewall, which nothing applies at a start in
  this WSL, had to be applied again. No data was lost by it; checks that were cut off were repeated or are named as not done.
- **The re-check stream removed data that was not its own.** Its race scripts deleted every webhook the first organization had,
  to make room for the race, and ended every API key of the administrator's account it worked as, not only those it had
  made; neither was recorded first. They were demo data, and the whole stack was removed afterwards, so nothing is to be put
  back; the scripts are kept as they ran and their index says so. A stream's cleanup must name what it created.
- A stream ended a loop of its own with a command that stops every container of the shared probe image; whether it ended another
  stream's probe cannot be told (w4a's report).
- The cold starts of w4a left eleven memory dumps in a folder of the Windows user (W4A-02). The stream counted two of them, read
  none and deleted all eleven.

## A follow-up in the tests

`IsolationMatrixTests…The_fund_s_identifiers_in_bodies_and_queries_change_nothing_and_show_nothing` fails when
`CrossOrganizationTests` runs before it in the same run: that class lets an employee of the fund into the first
organization as a guest,
and a reassignment then knows the person. Alone the class passes 16 of 16. It is an order dependence of two existing tests, not
caused by the fixes, and it is open.

## Suspicions never proven

| Suspicion | Stream | What is known |
| --- | --- | --- |
| A CL.0 request could poison another client's connection behind the proxy | s1 | One clean answer was seen; one client cannot disprove it |
| Many networks at once could lock new devices of a victim | s1 | The documented residual; every stream came from one address |
| A crafted live message delivered to a chosen browser through Valkey | s4 | Publishing is proven, delivery is not (S4-F4) |
| A tag with a workflow of its own could pass the documented check of an attestation | s11 | Only GitHub's settings stop it; for the owner (R7) |
| Tests of the samples job could influence the runner as the same user | s11 | Can be tried only on GitHub's runner |
| A crafted PDF freezes the reader's page for some 3 seconds | s10 | Not measured (S10-06) |
| A change of one's own password racing "end all sessions" | s2b | Inferred safe from the code; tried only with a harmless change |
| A forged signer beside a genuine national one; a counter-signature; an impostor of a listed authority | s9b | Reasoned from the code; no such file could be built |

Closed meanwhile: S2-S1 (device binding), S2-S2 (passkeys) and S2-S3 (timing) were tried live by s2b and held; the check of stored
markup in a browser, which s3 left open, was made by s3c and held; S3-02, the shared texts and S8-SUSP-01 are above.

## Not tested, and why

**Needs a qualified key, which no demo account has**
- A real signature on a route, the signing turn to its end, seals, annulment, signed resolutions and acquaintance, invited signers.
- The public page of a document signed on a route, and a revoked code. (s9b opened the public page of an imported
  document.) The evidence of taxpayer numbers; the signing tool's own parsing.
- The events signed, sealed and registered of webhooks. (Annulled and acquaintance-completed were not produced either.)

**Needs a service or a device the stack did not have**
- Sign-in through an OpenID provider or a directory: read in code only.
- Delivery of a webhook to a receiver: the live signature, redirects, DNS rebinding, 410, slow and huge answers.
- Push and Telegram beyond their "off" state; S3; OpenTelemetry; real SCIM clients; a passkey or a bound session of a real device.
- Recognition of scans (off).

**Would have changed the host or the stack** (the list of waves 1–3; wave 4 then tried the firewall after `apply`, a backup that is
cut off, forged pointers and each account's rights at the broker, and the images were built again twice)
- A restore, pruning; the start of a guest's admission again.
- Abuse of the broker beyond forged pointers by a taken-over container.

**Left out for time**
- Business rules read in code only: substitutes, groups and replacement, conditional stages, deadlines, registration, contracts and
  counterparties, appeals, archive and restore, destruction, submission limits and storage quotas.
- Some 30 lists were read, not fuzzed; injectors of number templates, tags, field keys and conditions; header and log injection.
- Uploads: PDFs with active content, encryption or bombs behind a correct cross-reference; the conversion of a hostile
  .docx to PDF; scans of
  appeals, incoming registration, replaced files; ZIP64, encrypted entries, links in archives; the answers of a full queue, a full
  quota and an unavailable scanner.
- Signatures: XML signature wrapping, a self-made time-stamp authority, a back-dated time, a request just under 120 MB, a full lane.
- The end of an API key by its date, the daily limit of foreign addresses, the digest and the limits of e-mails, the MCP answer limit.
- How soon a live connection ends after a block; a hostile name of a person in the browser; delivery of CSP reports.
- Changes of another organization's appeals, cases, templates and the like with real identifiers: left to
  `IsolationMatrixTests` so as not to
  risk the demo data.

**Outside a stream's reach**
- Runs of CI and of a release, and the settings of GitHub; `tools/IitProvenance/verify.mjs`; advisories for system
  libraries one by one.
- Port 80 and the default server there: the stack publishes 443 only.
- Several machines, a public certificate, DNS, mail signing.

Part of the plan of s3b ended when the testing tool's own safety check stopped a run; those cases were not retried.
