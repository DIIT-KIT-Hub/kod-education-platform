# S3c — the real-browser pass

Status: complete, 2026-12-28. Two confirmed findings (both Low/Info, both live confirmations of working-tree fixes not
yet deployed): **S3C-01** (cross-origin link starts a chat and admits a guest) and **S3C-02** (bidi override kept in a
stored file name). Everything else exercised **held**.

**Scope.** What only a real Chromium against `https://cabinet.test` can decide: does anything a person stores or links
**run, show or leak** in another person's browser. Every "held (by reading)" verdict of `s10-client.md` and its section
"For the browser pass", plus stored payloads planted by s3 / s3b. The deployed stack is of commit `578be226` (old code;
the chat fix of S10-01 is in the working tree, not deployed).

**Method.** Playwright 1.66.1 (npm `playwright@1.66.1`, `--ignore-scripts`) driving Chromium **161.0.8219.4** from the
official image `mcr.microsoft.com/playwright:v1.66.1-noble` (digest `sha256:6e51ecafc37c…`, 3.65 GB on disk / ~1 GB
download). One container at a time on the host network, `--memory 900m --shm-size 256m --ipc=host`,
`cabinet.test` and `evil.test` mapped to `127.0.0.1`, every other host resolved to nothing (`--host-resolver-rules MAP *
~NOTFOUND`), so no request can leave the machine. The site certificate is trusted two ways: Node through
`NODE_EXTRA_CA_CERTS`, Chromium through `--ignore-certificate-errors-spki-list=<sha256 of the live public key>` (the
exact key, not blanket `--ignore-certificate-errors`). Sign-ins are made over HTTP with the seeding library and the
cookies handed to the browser context (`context.addCookies`), one jar per context. Scripts: `scripts/s3c/`; raw logs and
screenshots stay in `/root/pen-state/s3c/out` (not in the repository).

Accounts used (only these, never the owner's, never `sysadmin`): `t.koval`, `t.ostapenko`, `v.boiko`, `z.levchenko`,
`m.koval` (ORG head of unit), `i.lytvyn` (ORG clerk), `i.fedorenko` (ORG employee with a system-administrator position:
news + administration), `t.symonenko` (FUND employee, for the cross-organization chat).

## Coverage

| # | Item | Verdict | What the browser showed |
|---|---|---|---|
| 1 | S10-01 chat link from another origin | **Broken (confirmed live)** — S3C-01 | A link, a 302 redirect, an auto-submitting GET form and `window.open` to `/o/ORG/chats?with=<id>` each created the chat with **no press**; a FUND member became an ORG **guest** (`FUND:Member` → `FUND:Member ORG:Guest`). `window.opener` was null (COOP). |
| 2 | Stored content in chats (REST + live + forward) | **Held** | Sanitizer strips `script/img/svg/iframe/form/base/style/math/template`; `javascript:`/`data:`/`vbscript:`/`blob:`/`file:` links → `href` removed; external links get `target=_blank rel="noopener noreferrer nofollow"`; `//host` and `/\host` resolved and rewritten as external. No dialog, no error, no CSP violation beyond report-only Trusted Types. Live edit shows the re-sanitized body; announcement region is plain text. |
| 3 | Stored content in news body / CSS overlay | **Held** | Sanitizer strips `script`/`img`(onerror)/`svg`/`iframe`/`form`/`base`/`math`; of a `style="position:fixed;inset:0;…;width:100vw;height:100vh"` it keeps only `width: 100vw` (allowed props are `text-align`/`width`/`min-width`), so **no overlay** — the rendered page had no fixed/absolute element over half the width. `javascript:` link → `href` removed; external link → `_blank rel="noopener noreferrer nofollow"`; gallery `data-full` to evil stripped; `srcset` dropped. As author and as a second reader: no dialog, no error, no outside request, no enforced CSP violation. |
| 3 | Stored content in text fields (ticket, titles, names, tags, file names) | **Held** (escaped); **RLO filename S3C-02** | A document title/tag of `s3c <img src=x onerror=…> <b>T</b>` / `<script>…</script>` renders as **literal text** (no element, no dialog, no CSP violation) in the card, the `<h1>` and the tab title — React escapes. Only two `dangerouslySetInnerHTML` sinks exist (chat body, news body), both exhausted above. A file name with U+202E survives on the deployed build — S3C-02. |
| 4 | Files in the viewer (huge PNG, PDF script, polyglots, 1251) | **Held** | Scripted PDF (OpenAction JS + widget AA + URI link): viewer shows "the file has scripts, the cabinet does not run them", canvases render, **no alert**, no outside request. 30000×30000 PNG document file: `<img>` from a `blob:` — Chromium's own image-size cap refused it (`onError` → "file may be corrupt"), **no crash, 15 MB, refused at 3 s**. Document upload rejects `.csv`/`.json`/`.xml`, SVG-as-`.png` (signature mismatch), and NUL-bearing `.txt`. |
| 5 | Navigation, return addresses, framing, opener, postMessage | **Held** | All 10 hostile `returnUrl` values (`//evil`, `/\evil`, `/%5c`, `/%09`, `https:evil`, `/o/ORG/../../evil`, `javascript:`, …) landed at `/` on `cabinet.test`. Former `/app/*` → same-origin (`/documents` or `/`), no open redirect. Cross-origin `postMessage`/forged `MessageEvent`: no effect. `window.opener` from the cabinet is null (COOP). Framing from evil: `contentDocument` opaque (unreadable). |
| 6 | Session: bfcache, two tabs, storage, cookies, service worker | **Held** | `localStorage` holds only `odc-colors`; `sessionStorage` only `odc.last-page`/router scroll; no IndexedDB, no Cache Storage, **no service worker**. `document.cookie` is empty and the token cookies are invisible to JS (`HttpOnly`). After `POST /auth/logout` both tabs redirect to `/account/login` on reload and `localStorage` is emptied (`Clear-Site-Data: storage`). A GET read in a second tab still answered 200 for a few seconds after logout — by design (`SignInStandings` re-checks a read at most every 5 s; the stateless access cookie is self-valid ≤ 5 min), then 401. |
| 6 | Workers' own CSP (item 7) | **Held** | Path-based, live: `/push-worker.js` → `default-src 'none'; img-src 'self'`; `/assets/workers/*` → `default-src 'none'; script-src blob:; connect-src 'self'`; `/assets/pdf/*` → `default-src 'none'; script-src 'wasm-unsafe-eval'` (no `connect-src`, so **no network**). `X-Content-Type-Options: nosniff` on all. |
| 7 | CSP / Trusted Types walk of the main pages | **Held** | **Employee 17 pages + administrator 20 pages: zero enforced CSP violations, zero console errors from the cabinet's own code.** The real CSP **enforces** `script-src 'self'`, `script-src-attr`, `style-src-elem`, `base-uri`, `img-src`, `frame-src`, `object-src`, `form-action` (seen blocking the injected payloads); Trusted Types is report-only (`require-trusted-types-for`, disposition `report`), reporting the two expected `innerHTML`/`DOMParser` sinks. External `blob:`/`data:`/`javascript:` scripts on the main document are not allowed (no `unsafe-eval`, no external host). |
| 8 | Clickjacking / UI redress of dangerous actions | **Held** | Cabinet pages carry `X-Frame-Options: DENY` + `frame-ancestors 'none'`; framed from evil the document was opaque. Stored content cannot draw a fixed overlay (news keeps only `width`/`min-width`/`text-align`; chats strip `style` entirely), so no in-page redress of a dangerous control. |

## Confirmed findings

### S3C-01 — Opening a link from another origin starts a chat and admits a cross-organization guest, no press (Low)

- **Where:** `src/ODC.Client/src/features/chats/pages/ChatsPage.tsx` (the `?with=` effect calls `chatApi.openDirect`
  unconditionally as the page mounts); server `OpenDirectChatHandler` + `ChatService.AdmitPeopleAsync`.
- **Confirmed live.** Signed in as `t.koval` (ORG), a page served from `http://evil.test:8099` reached
  `https://cabinet.test/o/ORG/chats?with=<id of t.symonenko, a FUND member who was no guest of ORG>` four ways:
  - plain `<a>` link (one click on the attacker page) → chat created;
  - **302 redirect** → chat created with **no press at all** (`POST /o/ORG/api/v1/chats/direct` fired on load);
  - **auto-submitting GET `<form>`** → chat created, no press;
  - **`window.open`** → chat created, no press.
  The attacker's organizations went from `FUND:Member` to `FUND:Member ORG:Guest` — a member of another organization
  became a guest of ORG with `chats.use`, able to write to the victim. `window.opener` seen from the cabinet was `null`
  (COOP `same-origin` holds), so the opener cannot read the cabinet or set its masked address.
- **Impact:** a cross-organization (or former-member) person who gets a member to open a link — or merely to visit a page
  that redirects — becomes a guest of that organization and opens a one-to-one chat with the member. No other data is
  disclosed; the guest sees only their own chats.
- **Severity:** Low. One member interaction (a visit) is enough, but nothing is read and the effect is a single chat
  admission. `CVSS:4.0/AV:N/AC:L/AT:P/PR:L/UI:P/VC:N/VI:L/VA:N/SC:N/SI:N/SA:N`.
- **Fix:** the working-tree change (open an existing chat on `?with=`, create only on a `startsChat` history-state mark a
  cross-origin link cannot carry) fixes it; this run confirms the deployed build is still vulnerable. Test:
  `ChatsPage.test.tsx` — opening `?with=` alone sends no `POST /chats/direct`.
- **Accepted in the guide?** No. `s10-client.md` raised it from code as S10-01; this is its live confirmation, including
  the cross-organization guest admission.

### S3C-02 — A document/attachment file name keeps bidirectional override characters (deployed build) (Info/Low)

- **Where:** file-name handling on the deployed build (`578be226`) has **no** `Guard.FileName`: at that commit
  `src/ODC.SharedKernel/Domain/Guard.cs` contains no `FileName` method. The working tree adds one that strips control
  characters and bidi marks (`IsDirectionMark`: U+061C, U+200E/F, U+202A–U+202E, U+2066–U+2069), noted in its own comment
  as "security test of 2026-12-28, S10-04".
- **Confirmed live.** A document uploaded with the name `invoice\u202Ecod.pdf` / `rahunok\u202Efdp.docx` keeps the
  U+202E in the stored name; the document card and the browser tab title show it, so the displayed name is visually
  reversed and its apparent extension can be spoofed. **Mitigations already in place:** the file is still served with its
  true `Content-Type` and extension; the HTTP `Content-Disposition` carries an ASCII `filename=` with the override
  replaced by `_` (`invoice_cod.pdf`) beside the RFC 5987 `filename*` that keeps the real byte, and the client's download
  link uses `download=""` (the browser takes the sanitized disposition name). So the **saved** file is not mis-extensioned;
  only the **on-screen** name is reordered.
- **Impact:** a social-engineering display spoof (a file that looks like `…xcod.docx` but is `…fdp.exe`-shaped), bounded
  because document uploads accept only a fixed type list and the served type/extension are correct. No code execution.
- **Severity:** Info/Low. `CVSS:4.0/AV:N/AC:L/AT:N/PR:L/UI:P/VC:N/VI:L/VA:N/SC:N/SI:N/SA:N`.
- **Fix:** the working-tree `Guard.FileName` (strip control + bidi marks) applied on every stored file name; this run
  confirms the deployed build does not yet strip them. Test: a name with U+202E stored and shown has the mark removed.
- **Accepted in the guide?** No — it is the live confirmation of S10-04, whose fix is in the working tree, not deployed.

## Suspicions, not proven

- None outstanding. Every payload that reached a render was either neutralised by the server sanitizer (chats, news) or
  escaped by React (titles, tags, names, text previews), and the one bypass path (route interception, i.e. a forged
  server response = MITM) was still stopped by the enforced CSP: injected inline `onerror` blocked (`script-src-attr`),
  injected `javascript:` anchor refused on click (no dialog), injected attachment `url` ignored (the client derives the
  href from the attachment id). None of these are reachable without breaking TLS or the sanitizer.

## Not tested, and why

- **S10-06 — a PDF near the strict reader's limits (hundreds of thousands of objects) freezing the page's thread (3 s
  deadline).** Not exercised live: that reader runs in the **signing wizard** (`shared/signing/pdfStructure.ts`), which I
  was scoped to open only "up to but not reading a key", and it needs a document in signing with me as a signer holding a
  confirmed tax number. The server-side strict reader's bounds are measured by reading in streams S5/S6. The card/preview
  PDF viewer (pdf.js) renders pages lazily; a 40-page scripted PDF opened without freeze or script execution (item 4).
- **Typing indicator / chat header / profile name with a hostile display name.** Not exercised by mutating a profile
  name (a persistent change needing the step-up code, out of scope to leave behind). Covered by analysis: names are never
  passed to the two `dangerouslySetInnerHTML` sinks; React escapes them, as the live title/tag test shows.
- **Huge PNG as a *chat* photo.** Tested as a *document* file (the no-reprocessing path). A chat/avatar photo goes through
  `VipsImageProcessor`, which rejects over-pixel images at upload (proven at the API level in stream s3b); the document
  path is the one with no server reprocessing, and there Chromium's own decoder capped it.
- **CSP-report delivery to `/csp-reports`.** Enforced violations were triggered, but no POST to `/csp-reports` appeared in
  the web container log within the run: headless Chromium batches Reporting-API reports out-of-band and the pages were
  closed before the flush. Not a product defect — the endpoint is present and wired (`CspReports`, `SecurityHeadersMiddleware`).
- **Framing distinction.** The evil-origin iframe's `contentDocument` was opaque (unreadable), which is the security
  outcome; I did not separately distinguish "blocked by `X-Frame-Options: DENY`" from "loaded but cross-origin opaque".
  The DENY + `frame-ancestors 'none'` headers are present (read from `SecurityHeadersMiddleware`).

## Method notes and cleanup

- **Certificate trust** was scoped: Node via `NODE_EXTRA_CA_CERTS`, Chromium via
  `--ignore-certificate-errors-spki-list=<sha256 of the live public key>` — **not** blanket `--ignore-certificate-errors`.
- **Container** `mcr.microsoft.com/playwright:v1.66.1-noble` (digest `sha256:6e51ecafc37cbc4a35e851b5610767561f89e7f0de7d2e91032b74a24f854199`,
  ~3.65 GB on disk). One container at a time, `--rm`; all removed. The PNG-bomb run was memory-capped (900 MB) and made one attempt.
- **Data created and deleted:** 2 one-to-one chats (both newly created — ids `01a2ba5x`, the demo chats are `01a2b5xx`;
  deleted, verified 404) and 7 draft documents under `m.koval` (all deleted, 204); one news article under `i.fedorenko`
  (published for a few seconds for the render test, then unpublished and deleted). `state.made` is empty.
- **Left behind (cannot undo from here):** `t.symonenko` (FUND) is now an admitted **guest of ORG** from S3C-01; the chat
  that admitted them is deleted, so the admission has no live evidence and the next app start's
  `Memberships.SettleParticipationsAsync` reconciliation will drop it — I cannot force a restart (out of scope). Accounts
  signed in during the run (`t.koval`, `v.boiko`, `t.symonenko`, `z.levchenko`, `m.koval`, `i.fedorenko`, `t.ostapenko`)
  may have had their authenticator enrolled / a default photo set by the seeding library if they lacked one. Audit
  entries for the above actions remain.
