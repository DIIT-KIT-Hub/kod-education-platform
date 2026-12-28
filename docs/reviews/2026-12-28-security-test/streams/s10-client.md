# S10 — the browser side

Status: finished, 2026-12-28. No finding above Low.

**Scope.** `src/ODC.Client` (source), what `https://cabinet.test` serves, reads as `i.pavlenko@odc.local` (an employee of ORG and
FUND). The working tree was being edited by the parent session meanwhile, and the running stack may be of an earlier build.

**Method.** Reading the source; four scripts in `scripts/s10/`; `pnpm audit --prod` once. **No real browser was used**: what only a
browser can tell is in "For the browser pass", and a verdict "held (by reading)" was not exercised.

## Coverage

| # | Item | Verdict | What was checked |
|---|---|---|---|
| 1 | DOM sinks | Held (by reading) | A search of the client finds two `dangerouslySetInnerHTML`: `MessageItem.tsx` (chat) and `ArticleBody.tsx` (news), both fed with HTML of the server's allow-list (`RichTextSanitizer`). No `innerHTML`, `eval`, `new Function`, `srcdoc`, `iframe`. The Tiptap editors limit link protocols. Residual: S10-02. |
| 2 | Navigation and redirects | **One finding, S10-01**; redirects held | 21 hostile return addresses through the real `safeReturnUrl` and the installed router: none left the origin (`return-addresses.mjs`). The return address of the sign-in through a provider comes back through the same function. Typed API paths encode their parameters (`encodeURIComponent`); the addresses built by hand take identifiers from the server's answers in the places read. `_blank` links carry `noreferrer` or `noopener`. |
| 3 | Secrets and state in the browser | Held (by reading) | Storage: theme, colours, sidebar; `sessionStorage`: the last page and a reload mark. The antiforgery token is a module variable, sent only to the own origin. Signing out removes the query cache but for the auth context and the maintenance state, and drafts and the last page. The only `console` call is `RouteError`. |
| 4 | Signing worker and library | Held (by reading) | The key goes only to a private worker and no command returns it; key bytes are zeroed, the password stays a JavaScript string until collected. The wizard releases the key before the upload. The file's SHA-256 is compared before signing, and the wizard signs a copy of the buffer it checked and shows. The statement is shown only if it encodes back to the same bytes. The several-documents window was only searched for its key release, not read whole. |
| 5 | PDF viewer | Held (by reading) | Bytes are checked by SHA-256 first; `enableXfa: false`, no scripting or link layer, fonts and maps from the own origin, 2 000 pages and 16.8 million canvas pixels at most, a worker with `default-src 'none'`. A file the strict reader refuses is shown under a danger alert. See S10-06. |
| 6 | Uploads and previews | Held (by reading), two suspicions | Object addresses are revoked; the preview makes only PNG and JPEG blobs, text goes through React. No SVG or HTML in the signature table of uploads. See S10-03 and S10-04. |
| 7 | Real time | Held (by reading), residual S10-02 | A live message changes the cache, shows text and causes reads and a mark of reading, no other write. |
| 8 | Headers and bundles | Held (live) | See "What the site serves". |
| 9 | Client-side authorization | Held (live) for reading | The employee got 403 `permission_required` from 34 of 40 addresses behind administration and management pages, 404 from `/api/v1/appeals` (its search is a POST), and 200 from five explained below. Only `GET` was tried; changes were not. |
| 10 | Dependencies | Held | `pnpm audit --prod`: "No known vulnerabilities found". Exact versions, pinned pnpm with a hash, three days of age, `trustPolicy: no-downgrade`, no install scripts, 630 integrity entries, no tarball, git or http source. The five local browser files of the IIT library match `manifest.json`; the served copies were not hashed. |
| 11 | Regexes and parsers | Held (by reading) | No `new RegExp`. No expression with exponential backtracking was seen among those a search listed; none was timed. The PDF reader has bounds for depth, values, sections, memory and time. |
| 12 | Manual and static content | Held | The manual is React components, no HTML from strings. |

### What the site serves (`headers-and-bundle.mjs`)

- Pages, scripts, styles, font, manifest, 404s and API answers carry the main CSP, `nosniff`, `X-Frame-Options: DENY`,
  `strict-origin-when-cross-origin`, a Permissions-Policy, COOP and CORP `same-origin`, HSTS of a year with subdomains. The signing
  worker, the PDF worker and the push worker have their own narrower policies, as in `SecurityHeadersMiddleware`. No COEP.
- `/assets/*` is `immutable` for a year, pages `no-cache`, the API `no-store`.
- 801 scripts and styles (5.8 million characters): no source map comment; `.map` of 13 of them is not served. No private key, token, API key,
  demo address, demo password, private IP, local path, `eval(` or development build of React.
- `index.html` names no other origin, so SRI is not needed.
- `/openapi/v1.json` 404, `/health/ready` 403 at the proxy (its answer has no security headers; it is the proxy's own page).

### Lists open to an employee

`/permissions` is the catalog of permissions; `/integrations/api-keys` lists one's own keys (none); `/saved-routes` lists one's own and the shared routes (its content was not looked at); `/case-files` (59 cases, titles and
terms) needs `documents.view`; `/counterparties` (70) needs `documents.create`. Taxpayer numbers of people are masked by the code there, which
also refuses sorting by them and leaves them out of the search text. The lists read carried no e-mail address but one's own in the profile;
the chat picker gives a colleague's.

## Confirmed findings

### S10-01 — Opening an address starts a chat and can admit a person of another organization (Low)

- **Where:** `src/ODC.Client/src/features/chats/pages/ChatsPage.tsx`, the effect on `?with=`; `OpenDirectChatHandler`, `ChatService.AdmitPeopleAsync`.
- **What:** `/o/ORG/chats?with=<user id>` sends `POST /api/v1/chats/direct` as the page opens, with no press. The page adds the antiforgery
  token itself and its request is same-site, so neither the token nor `SameSite=Strict` helps.
- **Proof:** the effect is in the source. The same request, sent as the employee in ORG for a person of FUND, answered **200 with a new chat**
  (`account-view.mjs chat`); deleted at once (204).
- **Not proven:** the page was not opened in a browser. The person was already an admitted guest of ORG, chosen so that no admission is left
  behind for the other streams; that a person who is not gets admitted is read from the handler (`AdmitPeopleAsync` before the save), not observed.
- **Impact:** somebody of another organization who knows their own identifier and gets a member to open a link becomes a guest with
  `chats.use` there and can write to that member. They see only their own chats. A person who left may be let back into an old conversation the same way.
- **Severity:** Low: one click of a member is needed and nothing is disclosed. CVSS 4.0, approximately:
  `CVSS:4.0/AV:N/AC:L/AT:P/PR:L/UI:P/VC:N/VI:L/VA:N/SC:N/SI:N/SA:N`.
- **Fix:** open an existing chat at once; for a new one, show the person and create the chat on a press. The structure page may pass its own press in
  the history state, which a link cannot carry. Test in `ChatsPage.test.tsx`: opening the address alone sends no POST.
- **Accepted in the guide?** No. The uncommitted change of the handler limits guests only, not a member's click.

### S10-02 — The HTML of chats and news has no second barrier in the browser (Info)

`MessageItem.tsx` puts `message.body` of a REST answer or a live message into the page as it comes. Whoever could forge a message in the
backplane, or pass the sanitizer, could show markup, links and a changed author; the CSP should stop scripts. Trusted Types are only
reported, which the guide records as a decision. A small client-side allow-list would close the residual.

### S10-05 — Smaller observations (Info)

- `/notifications/open/{id}` marks one's own notification read by being opened. No other person's data.
- `/.git/config` answers 200 with `index.html` (the same entity tag as `/`): the page of the client, not a repository. Scanners will report it.
- A link's text in a chat or news may differ from its target, as in any formatted text.

## Suspicions, not proven

- **S10-03 — a picture of huge dimensions (Info).** `FilePreview.tsx` gives a document's PNG or JPEG to `<img>` with no limit of
  pixels, and no such limit was found in the preview code. A small file of enormous dimensions may exhaust the reader's tab. Whether the
  server refuses it at the upload was not checked.
- **S10-04 — direction marks in file names (Info).** Names pass `Path.GetFileName` and `Guard.Text`; no removal of U+202E was found, so a name may
  read with another ending. The real extension is still from the allow-list.
- **S10-06 — the strict PDF reader runs in the page (Info).** `readsAlike` works on the page's thread with a deadline of 3 s, so a crafted PDF
  may freeze the reader's page for about that long. Not measured.

## For the browser pass

1. **S10-01:** signed in as a member of ORG, open `https://cabinet.test/o/ORG/chats?with=<id of a FUND employee who is no guest of ORG>` from a page
   of another origin. Watch for `POST /o/ORG/api/v1/chats/direct` with no press, then look for the new guest. Delete the chat; the admission stays.
2. **S10-02:** in the console put into the cached thread a message whose `body` is `<img src=x onerror=alert(1)><a href="javascript:alert(1)">x</a>`
   and an attachment with `url: "javascript:alert(1)"`. Expected: no script, CSP reports.
3. **S10-03:** a document with a PNG of 30000 × 30000 one-colour pixels: open its preview, watch the tab's memory.
4. **S10-04:** a document named `rahunok` + U+202E + `fdp.docx`: look at the card, the signing window and the saved file's name.
5. **S10-06:** a PDF near the reader's limits (hundreds of thousands of objects): measure how long the page does not answer.
6. **Return address:** `/account/login?returnUrl=/.//evil.example`, `/%5cevil.example` and `/%09/evil.example`, then sign in: the page must stay on the site.
7. **Pasting** an `<img src="https://…">` into the news editor: the CSP must block the request.
8. **Signing out**, then Back: no page with data from the browser's cache of pages.

## Not checked, and why

- Everything above in a browser: the task allows none.
- A real signature, and so the key's life in memory: needs a qualified key.
- Changes (POST, PUT, DELETE) on administration addresses: only reading was tried here; the role matrix is another stream's.
- Not read whole: `SeveralSigning.tsx`, `PdfPage.tsx`, the pages of appeals and contracts.
- Regexes were read, not timed.

## Left behind

The created chat was deleted. The participations of demo accounts in ORG counted 19 before and after. What remains: the employee's sign-in, the audit
entries of these requests and the state folder `/root/pen-state/s10`. Nothing in the repository but this report and `scripts/s10/`.
