# Stream S7 — isolation between organizations and access to single objects (IDOR)

Status: complete. Stack at `578be226`, `https://cabinet.test`, 2026-12-28. Scripts and all rows: `scripts/s7/` (`README.md`,
`results.json`).

## Scope and method

The same person against objects that are not theirs: another organization's, unit's or person's, or in another state.
S6 covers address × role; `IsolationMatrixTests` already pins the cross-organization matrix in memory. This stream
repeated the reads on the deployed stack and staged the rules with objects of its own, each with a twin that must work.
Reads used real demo objects. Changes used this stream's own objects, or identifiers that exist nowhere, with four kinds
of exception: refused attempts on demo people (block, reset, end sessions), on one demo document, unit, chat, ticket,
notification, saved route and case.

## Confirmed findings

### S7-01 — A guest starts a one-to-one chat with any employee whose identifier they know (Low)

- **Where**: `POST /api/v1/chats/direct`, `Chats/Commands/OpenDirectChat/OpenDirectChatHandler.cs:36-49`. It asks
  `ChatService.CheckPeopleAsync` only whether the other person may use chats. `SearchChatPeopleHandler.cs:39` narrows a
  guest to the people of their chats or a whole address; `CreateGroupChatHandler.cs:36` and `AddChatMembersHandler.cs:36`
  refuse guests. The direct chat has no such check.
- **Reproduction** (`03`, `07`): `h.stelmakh` (FUND) is a guest of ORG by one document. `POST /o/ORG/api/v1/chats/direct`
  `{"userId": <an ORG employee in none of their chats>}` → 200 with a chat; `GET /chats/{id}` → full name, position and
  unit, photo; `POST …/messages` → 200, delivered. Three different employees tried, all 200. Twins: another guest of ORG, a
  FUND person unknown at ORG, an absent identifier → 400.
- **Impact**: whoever was let in for one document can learn the name and post of, and write to, any employee whose identifier
  they hold. Identifiers cannot be guessed (UUIDv7); a guest gets those of the author and participants of their
  documents, a former employee may have kept many. No document or chat of others opens.
- **Rule**: guide, "Permissions per organization" (the chat picker of a guest) and `ExternalParticipants` ("a guest neither
  finds nor brings in a third person"). The guide does not name the direct chat by identifier.
- **Fix**: for `OrganizationAccess.Guest`, let `OpenDirectChatHandler` accept only a person the guest shares a chat with, or
  have the request carry the whole address the picker was given. Put the condition in one query both slices use. If
  participants of a shared document should be reachable, say so there. Test: in `ChatTests`, a guest gets 400 for an
  employee they share nothing with, 200 for one of their chat.
- **Accepted already**: no. Vector (not scored): `CVSS:4.0/AV:N/AC:L/AT:P/PR:L/UI:N/VC:L/VI:L/VA:N/SC:N/SI:N/SA:N`.

### S7-02 — A former employee let in again as a guest reads the notifications of their time as an employee (Low)

- **Where**: module Notifications has no reaction to `LeftOrganization` and no use of `Member.LeftAt`;
  `NotificationInbox` and the list ask only for `UserId`. Compare `DocumentVisibility.FindAdmittedAsync` (`AdmittedAt >
  LeftAt`) and `ChatOffboarding`.
- **Reproduction** (`04b`): `k.savchenko` has an ORG document waiting and a one-to-one message with text. The administrator
  removes the only position: `GET /notifications` → 0 items. The person gets a position in FUND and is put on one new ORG
  route. `GET /notifications` → the new one **and** the old: the title and number of the documents that waited for them, and
  `Пономаренко … / раніше …`, the text of the message. The same documents and the chat answer 404 to them.
- **Impact**: text and titles of what the person has lost, including notifications never opened before leaving. Nothing newer than
  the departure was seen. Bounded by the retention (180 / 365 days).
- **Rule**: guide, "Leaving an organization": "they read and receive nothing of them, even as a guest let in later" (chats),
  "never what they authored or signed as a member" (documents).
- **Fix**: a handler of `LeftOrganization` in Notifications that deletes the person's notifications of that organization
  created up to `LeftAt`, doing nothing when they hold a position again (as `ChatOffboarding` does). Test:
  `NotificationTests` or `OrganizationLifecycleTests`: leave, be admitted by a document, list only the new notification.
- **Accepted already**: no. Vector (not scored): `CVSS:4.0/AV:N/AC:L/AT:P/PR:L/UI:N/VC:L/VI:N/VA:N/SC:N/SI:N/SA:N`.

### S7-03 — "Is typing" is still sent after `chats.use` was taken away (Info)

- **Where**: `src/ODC.Web/Realtime/LiveHub.cs:76` reads the permission from `Context.User`, fixed when the connection opened.
- **Reproduction** (`06`): S and K share a group, S has an open connection. The administrator denies S `chats.use`; REST refuses
  within 30 ms. `Typing(chat)` on the open connection → K receives `ChatTyping` with S's name.
- **Impact**: a name and a chat identifier, to members of a chat the person still belongs to, until the connection closes with
  its access token (by the guide, 5 minutes; not timed here). Messages did **not** reach S. Non-members' signals reached nobody.
- **Fix**: send it only when `ChatAudience` for that chat contains the caller. Test: `ChatAudienceTests`.
- **Accepted already**: no.

## Observations, not findings

- **A guest taken off a route keeps the notification with the document's number and the title they had been sent**
  (`Notifier.EraseForAsync` erases `Preview` only). That is what the guide says ("erase only the text a notification
  quotes"). The corrected title never appeared. A decision for the owner if a title counts as content.
- An employee may put a person of another organization on a route by identifier alone (201), though the search needs the whole
  address. `IsEligibleAsync` allows it by design; only a member can.
- The switcher labels an administrator admitted elsewhere "Guest"; the request still works, and is audited, as the platform's.

## Suspicions

None left open. One search hit during a correction looked like a leak. It was another document the person may read: repeated
with a unique text, the new text gave 0 hits and the text sent gave 1.

## Coverage

| Rule | Result | Checked |
|---|---|---|
| Reads across organizations | held | 1374 requests, table below |
| Reads inside one organization | held | 690 requests; 200 only for reference data |
| Guests | **S7-01**, else held | draft closed, card open 1.8 s after sending; register, filters, tags, links and counts show one document; author/unit/participant/counterparty/case filters, text search and export 403; 14 actions refused; no group chat, no added member |
| Correction after a refusal | held | guest and participant read title, tags, history, verification and file (guest, byte for byte) as sent; a person added meanwhile 404 |
| Correction after a withdrawal, taken off | held | 404 at once, same answer as for an absent document |
| Guest at the rest of the inventory | held | 401 addresses once; 30 answered 2xx, all one's own data, empty lists or public catalogs |
| Former member | **S7-02**, else held | changes refused after 0.16-0.30 s, reads after 0.17-0.33 s; documents, files, turn, chats, saved routes, photo with ETag, API key (403) closed; as a guest only the new document |
| Late departure | code read only | `ChatOffboarding` returns when a position exists, compares `JoinedAt` with `LeftAt` |
| Platform administrator elsewhere | held | a create and a delete at FUND and NORD in both trails, `[CODE]` in the platform's; not in FUND's pickers by surname |
| Units | held | head of another unit: 404 for a draft and a sent document, 0 in the register |
| Nested organization (staged) | held | its head and clerk: 404 on 3 documents of the upper one × 7 actions, people, cases; reassignment touched 0 |
| Work across organizations | held | `d.semeniuk`: only ORG and FUND items; NORD 403; a FUND notification marked at `/o/ORG` 404; others' 404 |
| Live channel | **S7-03**, else held | messages reach members only; none after the denial, the removal or the departure; unknown code 404 |
| Caches | held | denial of `chats.use`: change 28 ms, read 20 ms; `If-None-Match` 403 / 404 after the loss (304 before) |
| Identifier spellings | held | 15 spellings, 6 address forms. Three odd paths return the client's page, no data |
| Wrong kind, foreign identifiers in bodies | held | 7 kinds; units, counterparty, template, links, forwards, saved routes, annexes, comments, `exclude`, export |
| Changes of another's document | held | 18 changes × draft and sent, all 404 |
| Rounds, annexes, comments, messages, attachments, keys | held | 72 rows, own objects |
| Hidden = absent | held | 18 document addresses identical in status, body and headers; median of 60: hidden 33, FUND 35, absent 29 ms |
| What an organization's administrator learns | held | foreign address `address_unavailable`, own `conflict`; 3 numbers held elsewhere or not visible answered alike; people of two organizations and the platform administrator 403; number search 403 |
| Organization codes | as documented | signed in: 404 unknown, 403 existing; nobody: 401 for both |
| News draft, unattached image | held | 404 for card, image, thumbnail |

### Reads by identifier, per kind (`01-matrix.mjs`)

Objects of ORG, FUND and NORD × four people × the object's organization (`own`), the person's (`mine`), the plain address.
`own` is 403 without the permission, 404 for guests who hold it. Per address: `results.json`.

| Kind | Across: own | Across: mine, plain | Same organization, not theirs |
|---|---|---|---|
| Document, file, signatures, annulled, annexes, comments, views, history, links, verification and code, capture, checks, import, registration, resolutions, contract, case, long-term copy | 403 / 404 | 404 | 404 |
| Document for editing; rounds and entries | 403 | 404 | 404 |
| Resolution signature (ORG, NORD) | 403 / 404 | 404 | 404 |
| Chats, messages, attachments, thumbnails | 403 / 404 | 404 | 404 |
| Appeals | 403 / 404 | 404 | 404 |
| Requests and attachments, notifications, absences | 404 | 404 | 404 |
| Case: particulars / inventory, archive, evidence | 403 / 404; 403 | 404; 403 | 200; 403 |
| Destruction act, journal entries, template file, webhook deliveries, organization card, sign-in links | 403 | 403 | 403 |
| Counterparty and its documents | 403 | 404 | 200 (visible documents only) |
| Unit and staff | 403 | 404 | 200 (`structure.view`) |
| Person | 403 | 403 / 404 | 200 with `users.view`, else 403 |

Two cross-organization 200s are no leak: a person who works in NORD and ORG, read by an ORG head at ORG's address.
Requests' messages needed `?before=`, repeated in `08`: 404.

### Rows marked `ok: false` in `results.json`

Besides S7-01, S7-02 and S7-03: the notification title (above); the search hit (above); own API key list of a former member; a
missing ЄДРПОУ in `05` (repeated in `06`); a reassignment that replaced 0; a DELETE of a unit, an address that does not
exist; three paths answered by the client's page; two rows of `07` whose repeated form field let the first, permitted value
win (repeated in `08`: 400).

## Not tested

- **No data, needs a qualified key**: real signatures, annulled signatures, sent versions by annulment, signed files,
  taxpayer-number evidence, imports, invited signers, public codes in force, signed resolutions. Only the closed gate was seen.
- **No data in the demo**: destruction acts, case evidence, long-term copies, backup runs, passkeys, a draft news image, a webhook
  and a resolution in FUND.
- Changes across organizations of appeals, cases, counterparties, letterheads, templates, journals, groups, topics and SCIM
  with real identifiers: left out so as not to risk demo data; `IsolationMatrixTests` holds them. Guests' sweep used an absent identifier.
- `tax_number_taken` had no positive twin: the colleague's number was not visible to the temporary administrator.
- One's own e-mail change, the import as an oracle, the 60-a-minute limit of the people search, notifications by e-mail,
  webhooks' content, a guest's admission ending at a start (needs a restart), another process's caches.

## Left changed on the stack

- `k.savchenko`: position, permissions restored (checked in the database), FUND position removed. **Out of the group «ІТ:
  загальний (робочий)» and of one demo one-to-one chat**, as a departure does; a return does not undo it.
- `h.stelmakh`: all notifications marked read, the read ones deleted (by the sweep). They and `t.kovalchuk` are admitted at ORG;
  `d.nazarenko` has a profile copy at FUND, `k.savchenko` a participation at ORG.
- Unit `S7MY6K5ZTR` of ORG (`01a2ba1e-5d2f-76b3-b034-0ad91d0fb4ff`), a nested organization, deactivated: units have no deletion.
- 13 ORG documents (titles with `s7my`): in signing `01a2ba08-66f7-73ad-ac50-1234f65d5ba2`, `01a2ba08-6648-749f-b95c-1383f580f0db`,
  `01a2ba1a-1b88-7288-9766-41d0e118d832`, `01a2ba1a-1c68-70e8-ac12-f2057c7311de`, `01a2ba1c-71e2-7ee4-973a-f556f398f3cf`,
  `01a2ba1c-72f0-758e-96da-ed61bd5ffee9`, `01a2ba1c-b1d1-7140-9001-3aeb91bb7b9f`, `01a2ba1e-5540-7517-893c-faca796a6106`,
  `01a2ba21-4076-757a-8dcf-39b9c6b580ef`; refused `01a2ba15-21b9-71be-bc12-349827171bb9`, `01a2ba21-78df-7baa-bb1e-f1dd381175fb`;
  approved `01a2ba23-04da-7150-bcdb-4066486714ff` with its annex `01a2ba23-07f6-7900-958e-0528faaafe13` and the closed round
  `01a2ba23-29b1-726b-8983-3599d9c057d8`.
- One-to-one chats without a title: `01a2ba1a-1f56-79e4-8cc5-f2e181783b9d`, `01a2ba21-7c93-7c93-981b-0c5d7b550c57`,
  `01a2ba21-7d2b-7bb0-a46a-3178f23b0d7d`, `01a2ba15-47d7-7fe6-b134-82f19448da81`.
- Deleted again: group chats, saved routes, drafts, two counterparties; the API key is revoked. Notifications and audit entries of
  all this remain. No lock was caused.
- The sweep first logged the beginning (some 100 characters) of a ten-minute taxpayer-number challenge token of `h.stelmakh`, against the
  rule of four characters. It is no credential; the logs were masked, and it is in no file of the repository.
