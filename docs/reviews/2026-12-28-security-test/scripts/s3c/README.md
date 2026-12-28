# s3c — real-browser pass scripts

Playwright (Chromium 161, image `mcr.microsoft.com/playwright:v1.66.1-noble`) driving `https://cabinet.test` from inside
a WSL container, one container at a time, host network, every host but `cabinet.test`/`evil.test` resolved to nothing.
Findings and method: `../../streams/s3c-browser.md`. Raw logs + screenshots stay in `/root/pen-state/s3c/out` (WSL), not
in the repo.

## Running

- One-time: `bash setup.sh` (makes `/root/pen-state/s3c`, installs `playwright@1.66.1` with `--ignore-scripts`).
- A script: from Git Bash, `bash w.sh <name>.mjs` (an `.mjs` runs in the browser container; a `.sh` runs directly).
  Env: `MEM=900m SWAP=900m LIMIT=<seconds> bash w.sh <name>.mjs`. Example: `LIMIT=240 MEM=900m bash w.sh 04b-bomb.mjs`.
- `run-browser.sh` is what `w.sh` calls for `.mjs`; it trusts the site by SPKI (not blanket `--ignore-certificate-errors`),
  caps memory, and removes any prior `s3c-browser` container first.

## Files

| File | What it does |
|---|---|
| `setup.sh` | One-time state folder + Playwright install. |
| `run-browser.sh` / `w.sh` | Container runner; `w.sh` is the entry point. |
| `lib.mjs` | Shared helpers: `launch`, `person` (sign in over HTTP, hand cookies to a context, one jar each), `api`, `go`, `second` (evil origin on :8099), `form`, `message`, `seen.take()` (dialogs/console/errors/CSP violations/outside requests/navigations), `state`/`made`/`store`. |
| `gen.mjs` | File builders: `bombPng(w,h)` (a streamed PNG decompression bomb), `writePdf(objects)`, (scripted-PDF helper inline in `04-viewer.mjs`). |
| `01-chat-link.mjs` | **S10-01 / S3C-01.** Link, 302, auto-form, `window.open` from evil → `/o/ORG/chats?with=<id>`: chat created with no press; a FUND member becomes an ORG guest. `window.opener` null. |
| `02-chats.mjs` | Stored content in chats: 24 raw payloads through REST, sanitizer verdict, external-link `rel/target`, edit/forward/delete, hostile-answer CSP enforcement. |
| `03-news.mjs` | News body (Tiptap) raw by `i.fedorenko`: sanitizer (only `text-align`/`width`/`min-width` CSS survive, no overlay), rendered as author + second reader, and a hostile-answer CSP check. Publishes briefly, then unpublishes + deletes. |
| `04-viewer.mjs` | Viewer: scripted PDF (no script runs), SVG-as-png/HTML-as-txt/csv/json/1251 upload acceptance, text preview. |
| `04b-bomb.mjs` | **S10-03.** 30000×30000 PNG document file in the viewer (one attempt, memory-capped): Chromium's own cap refuses it, no crash. Plus a `.txt` HTML-as-text preview. |
| `05-nav-csp.mjs` | **Items 5, 7, 8.** Framing from evil, 10 hostile `returnUrl`s, former `/app/*`, `postMessage`, and a CSP walk of 17 employee + 20 admin pages. |
| `06-session.mjs` / `06b-signout.mjs` | **Item 6.** Storage/cookies/service-worker enumeration (keys only), sign-out + two tabs + reload, and a hostile attachment/body injected by route interception (CSP blocks it, attachment `url` ignored). |
| `07-rlo.mjs` | **S10-04 / S3C-02.** A file named `…\u202E….pdf/.docx` on the card: displayed name, download attribute, `Content-Disposition`. |
| `08-workers.mjs` | **Item 7.** The workers' own CSP headers (`push-worker`, `/assets/workers`, `/assets/pdf`) + a document title/tag with HTML rendered as text. |
| `99-cleanup.mjs` | Deletes everything in `state.made` (the two chats + the documents) and verifies the chats are gone. Already run; `state.made` is empty. |

## Secrets

None in these files. Sign-in is done by the seeding library over HTTP (localhost), the cookies are handed to the browser
context; no password, token or cookie value is printed or stored in the repo. Cookies live only under
`/root/pen-state/s3c/ctx-*.json` in WSL.
