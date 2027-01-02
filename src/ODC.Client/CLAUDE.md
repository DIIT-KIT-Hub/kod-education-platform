# CLAUDE.md — ODC.Client (React SPA)

The whole interface of the cabinet. `ODC.Web` serves the built `dist/` at `/` (development: `Spa:Root` =
`../ODC.Client/dist`; publish: `ClientApp`). The API, cookies and CSP are same-origin, so there is no dev server with a
proxy: build and reload.

```bash
pnpm install
pnpm dev                    # vite build --watch --mode development; reload the page after a rebuild
pnpm typecheck && pnpm lint && pnpm test && pnpm build    # build = production, fails on a missing English text
pnpm e2e:server             # ODC.Web for the end-to-end tests (isolated; see "End-to-end tests")
pnpm e2e                    # Playwright
pnpm format                 # Prettier (4 spaces from .editorconfig); format only the files you changed
pnpm i18n:extract           # after changing texts; then fill every English msgstr in src/locales/en/messages.po
pnpm api:types [url]        # regenerate src/shared/api/schema.d.ts from a running server's /openapi/v1.json
                            # (scripts/api-types.mjs; 7180 by default; uploads are typed as Blob)
```

A development build (`npx vite build --mode development`) does not fail on missing translations — useful while
verifying, but run `pnpm build` before finishing.

## Stack

Always the newest versions (`pnpm up --latest`; exact versions, `savePrefix: ""`): React 19 + React Compiler
(`@rolldown/plugin-babel` + `reactCompilerPreset`), Vite 8, TypeScript 7 (strict, `noUncheckedIndexedAccess`;
`exactOptionalPropertyTypes` is off — it fights CSS-module classes and React props), React Router (data mode,
`createBrowserRouter`, lazy routes), TanStack Query, openapi-fetch + openapi-typescript, react-hook-form + zod, Lingui,
lucide-react, Vitest + happy-dom + Testing Library + MSW.

TypeScript 7 (the native compiler) has no programmatic API yet, so it runs side by side with TypeScript 6 as the
TypeScript team recommends: `@typescript/native` is an alias of `typescript@7` and provides `tsc` (typecheck, build),
while `typescript` is an alias of `@typescript/typescript6` for the tools that import the compiler (typescript-eslint,
openapi-typescript). Update both aliases together; drop the TS 6 alias once typescript-eslint supports TypeScript 7.

**`@babel/core` stays on 7.x** although 8 is out (the one exception to "always the newest"): `babel-plugin-react-compiler`
1.0.0 is written for the syntax tree of Babel 7, and under Babel 8 it gives up, without a word, on every component whose
props pattern holds a default value (`{ type = "button" }`: 81 components, `Button`, `Icon`, `DataGrid` and the document
card among them, were not compiled until 2026-12-26). Dependabot ignores its major updates for that reason
(`.github/dependabot.yml`: lift it with the move). Move to 8 only with a compiler that supports it, and count the
compiler's own `CompileError` events before and after (its `logger` option; `docs/UI-REVIEW.md` has the numbers).

**What the React Compiler does not compile** it skips silently, the whole component or hook: `try … finally`, a `try`
without `catch`, a loop, `?:`, `&&`, `??` or `?.` inside `try`, `throw` inside `try`, `x++` of a variable a callback
captures, `(a || b) && c` in JSX. Such a component still works, only without memoization. In a component drawn often
(a card, a form, a grid) lower the busy flag through `finallyDo(work, onEnd)` (`shared/lib/finallyDo.ts`) and keep loops
in a function outside the component, as `DocumentPage`, `DocumentEditorPage`, `Wizard` and `DataGrid` do; some seventy
smaller components (dialogs with a busy button) are still skipped for `try … finally`.

**No UI libraries**: every component is written by hand (the design system lives in `shared/ui` and `shared/styles`).
Add libraries only for real infrastructure, never for trivial cases: `@tanstack/react-virtual` (headless: it measures and
windows rows, draws nothing) is the one for long lists (`MessageList`), `pdfjs-dist` the one that reads a PDF (`shared/pdf`).

## Structure

bulletproof-react, enforced by `no-restricted-imports` in `eslint.config.js`: `src/shared` (api, i18n, lib, pdf, realtime,
session, signing, styles, ui) ← `src/features/<feature>` (a feature never imports another feature) ← `src/app`
(`router/`: the routes and guards, `layout/`, `pages/`, `providers/`: the query client).

Folders (`src/test/architecture.test.ts`):

- A feature holds only folders, each of one kind:
    - `api/<feature>Api.ts`: its queries and calls;
    - `components/`, `pages/`;
    - `hooks/`: `use…` hooks and contexts;
    - `lib/`: plain logic (`flow.ts`, `display.ts`, `send.ts`, the manual's `contents.ts`);
    - `testing/helpers.ts(x)`: factories and helpers of its tests;
    - `assets/`, and the manual's `content/` and `images/`.
- A test lives beside what it tests (`pages/notifications.test.tsx` covers the pages).
- Any folder holds code files or folders with code, never both. Only `src/` itself keeps `main.tsx` and `env.d.ts`. Cross-feature state (the auth context, permissions) lives
  in `shared/session`. Imports across folders use `@/` (`./x` only for a sibling): every override of the rule repeats
  `aliasAcrossFolders`, since an override replaces the rule's options. The lint also runs `jsx-a11y` (recommended;
  `no-autofocus` off) and type-aware rules (floating and misused promises, `await` of a non-promise, needless casts); a
  deliberate exception (a backdrop click that Escape already covers, a grid whose days take the focus) is an
  `eslint-disable-next-line` with the reason on the line above.

`features/auth`: `LoginPage`, `TwoFactorPage`, `RecoveryPage`, `SetupAuthenticatorPage` (re-enrolment after an
authenticator reset), `ActivationPage` (the activation wizard), `PhotoPage`, `ChangePasswordPage` (voluntary, from
Profile → Security), `LockoutPage`; shared pieces in `components/`: `AuthenticatorEnrollment.tsx`
(`LinkAuthenticator`, `RecoveryCodes`, `AuthenticatorCodeForm`), `MailboxCode` (the e-mailed code that comes before the QR
code after an administrator's reset: `email_code_required`), `PhotoForm`, `AuthHeader`, `AuthLayout`. `UnsubscribePage`
(`/unsubscribe#token=…`, for anybody, signed in or not): opening it changes nothing, only its button stops the e-mails.

## Organizations (`/o/:code/…`)

Every organization has a database of its own; the server serves its pages and API under `/o/{code}/…` (a plain address
is the user's default organization). `shared/api/organization.ts` reads the code from the address once at start
(`organizationBase`): the router's `basename`, the API client's `baseUrl` and the hub address use it, so routes and
`api.GET("/api/v1/…")` stay as they are. Links the browser fetches itself (files, exports) go through `apiUrl(path)`.
The auth context carries `organization` (the page's) and `organizations` (where the user may go: `Member`, `Guest`,
`Platform`); `useOrganization()` / `useOrganizationNames()` in `shared/session`. `OrganizationSwitcher` (app
layout: a quiet line at the top of every page of the shell, without a frame) shows the current organization (for a person of
one organization its name alone, the short name and the code in the tooltip; else the switch and how the user works there), switches by loading the cabinet again at the other address (`openInOrganization`: a fresh cache for
another database) and leads a platform administrator to `/admin/organizations` (`OrganizationsPage`: totals and the
registry) and on to one organization (`OrganizationPage` at `/admin/organizations/:code`: figures, administrators, the
registry, the database and files, its people with a search, its latest events), whose header alone has the actions
(`useOrganizationActions` in `features/admin/components/OrganizationActions`: suspend, resume, passwords, delete). The manual's screenshots
`organization-bar`, `admin-organizations` and `admin-organization` show them. Lists gathered from several organizations
(notifications, the home page's documents, chats) carry `organizationCode`: `linkTo` /
`OrganizationLink` open an item of another organization with a full load there, and calls about such an item pass
`baseUrl: organizationApi(code)` (notifications). The unread count of a live notification is that of its organization
only, so `NotificationSync` reads the badge again. The news belong to no organization: they are the cabinet's own
announcements, the same everywhere, carry no code and open in the organization of the page — a reply under one too, although its
notification may be kept in another organization (`NotificationItem`: marked and deleted there, opened here).

## Account activation (`/account/activate`)

There are no temporary passwords. `ActivationPage` is one form with a read-only stepper (`shared/ui/StepProgress`):
Пошта → Код → Пароль → Автентифікатор → Фото. Calls: `activationApi` in `features/auth/api/authApi.ts`
(`/api/v1/auth/activation`, `/code`, `/password`), then the usual `authApi.enroll` / `authApi.twoFactor` and
`uploadPhoto`. The server keeps the state in an HttpOnly cookie; after a reload the page asks `GET activation`, and when
there is none, `GET login/pending` (password already set → the authenticator step). It reacts to the error codes
`activation_invalid`, `activation_expired`, `no_activation`, `too_many_codes`, `email_unavailable`. The guard
`requireActivation` sends a signed-in user to `/` or `/account/photo`. The sign-in page links here ("Вперше в КОД?").
The recovery codes exist only in the answer that links the authenticator: `RecoveryCodes` shows them before anything else is
loaded and finishes the sign-in (`completeSignIn`) when the person goes on, with another try after a failure. The queries of
the sign-in steps (`signInStepKeys`) belong to one password step: every right password forgets them (`forgetSignInSteps`).

## Rules

- **CSS Modules only** (`*.module.css` next to the component, `localsConvention: camelCaseOnly`). Tokens, themes, base
  styles and fonts are `:global` in `shared/styles/global.module.css`; reusable layout/text utilities are in
  `shared/styles/layout.module.css`. Shared keyframes are global (`ds-*`) and used **only** through the `--ds-anim-*`
  custom properties: a keyframe name written in a module's `animation` is renamed to a local one. Local keyframes
  (`@keyframes settle`) are fine. Global selectors on `<html>` state: `:global([data-sidebar="collapsed"]) .x`.
  Inverse surfaces set `data-inverse`, buttons read it for the ink colours.
- **Data**: `shared/api/client.ts` (`api`, typed by `schema.d.ts`) adds `X-CSRF-TOKEN` to state-changing requests and
  reports 401s (`reportEndedSignIn`, also used by `downloadFile`); multipart bodies are typed by the schema and sent
  with `bodySerializer: toFormData` (`shared/api/formData.ts`: lists once per item, items with fields of their own by their place —
  `stages[0].participants[1].userId` —, files with their names, empty values left out; the server binds the names regardless of case), never `body: {} as never`; `unwrap()` turns a failed
  call into `ApiError(status, code, detail, path)` (`detail` is already translated, empty without a problem body);
  `describeError(error, fallback)` for messages. The JWTs stay in HttpOnly cookies — scripts never see them.
- **A confirmation with the second factor** (`shared/api/stepUp.ts`, dialog `shared/session/StepUpHost` in the root layout):
  the client of `api` answers a 403 `step_up_required` by itself — it opens the dialog (a code or a passkey), then sends the
  refused request once more; requests refused together share one dialog, and declining leaves the refusal as the answer. A
  page writes nothing for it, but a change must go through `api` (never a bare `fetch`). A 400 of the same code is the
  profile's own field. The tests' `renderPage` shows the dialog too.
- **The time of the sign-in** (`shared/session/sessionWatch.ts`, shown by `app/layout/SessionWatch` inside
  `SignedInOutlet`): the server's idle hour counts only what this watch reports — the pointer and the keyboard, at most
  every two minutes, the last use always; polling, refetches and the live connection prolong nothing. It warns two minutes
  before an idle sign-in ends (any movement prolongs it) and five before the 12 hours run out, and asks the server right
  after the end, whose 401 leads to the sign-in page. The tabs share the end over a `BroadcastChannel`.
- **One identity for all tabs** (`shared/session/identity.ts`, started in `main.tsx`): the tabs share the cookies, so each
  tells the others over the same channel whose context it loaded or forgot (the account's identifier, null for nobody —
  nothing else of the person), and a tab that shows somebody else forgets everything (`forgetLocally`) and loads the
  application anew, at the sign-in page for null. Messages may be missed, so the context is also asked when the page is shown
  again (every 15 s at most) and after a 400 `antiforgery`. A message of another tab is only a reason to ask the server
  (`watchIdentity`): the page forgets everything and leaves only when `/auth/context` names somebody else or nobody; the
  messages share one question, at most one every two seconds (review R6-C04). A page that would lose something for good
  (recovery codes, an
  unfinished sign-out) holds the tab with `usePageHold`; it must show no data of the cabinet. So recovery codes made in the
  profile (new codes, a new authenticator) are shown on a page of their own, `NewRecoveryCodesPage`
  (`/profile/recovery-codes`: in the first chunk, outside the shell, no loader; review R6-C05): the cards hand the codes
  over in the memory of the tab (`features/profile/lib/newRecoveryCodes.ts`, never the cache, the history or the storage),
  the page ends the live connection, whose question about the sign-in would lead away, and «Повернутися до профілю» asks
  the server who is signed in: the same person goes back inside the application, anybody else gets a full load. Without
  codes (a reload, the address, "back") it leads to `/profile/security`.
- **The live connection asks before it tries again** (`shared/realtime/live.ts`): after a failed start, a failed reconnect or
  a close by the server it calls `GET /api/v1/auth/session` through `api`; a 401 ends the connection and leads to the
  sign-in page, anything else keeps the growing pauses. SignalR's own errors tell no 401 from a network failure.
- **The browser's storage may be emptied under a running page**: the server sends `Clear-Site-Data` with a sign-out and with
  the 401 that ends a sign-in. Read it as possibly empty at any time and keep nothing there that must last; the theme is the
  browser's own choice, so `shared/lib/theme.ts` remembers it and `restoreTheme()` writes it back after these answers.
- **Failed loads are toasts, never blocks on the page.** The query cache (`createQueryCache` in
  `shared/api/loadErrors.ts`, used by the app and by `createTestQueryClient`) shows every query that still fails after
  its retries as an error toast: the server's message, else "could not reach the server" (network) or "could not load
  the data". Identical visible toasts are not stacked. A 401 that ended the sign-in is skipped (the client leads to the
  sign-in page); a 401 of a sign-in step is shown. Pages do not render `isError` alerts: they keep their frame (header,
  breadcrumbs, filters) and leave the content empty. Query `meta.loadErrors`: `"refusal-is-content"` when the page
  shows a refusal as its own state (`isRefusal(error)`, a 4xx answer but 401, 408 and 429, which say nothing of the item, review R11-E03: document / article / unit / chat not found, a document that
  cannot be edited), `"quiet"` when the page reports it itself (the auth context → route error page). **A reload that
  failed never takes away what the page shows**: a page decides by its data, not by `isError` — `data === undefined ||
  isGone(error)` (403, 404, 410) is the empty or "not found" state, anything else (no connection, a busy server, a limit)
  keeps the loaded data under the toast. A page chunk that did not load is the route's error page (`RouteError`) inside the shell;
  `watchNewBuild` reloads the page for a newer build only when the server gives it (review R11-E05).
- **Maintenance** (`shared/maintenance`; root `CLAUDE.md`, "Maintenance mode"): `useMaintenance()` tells the phase, worked out from the
  window's times and the server's clock. The shell shows the banner, the strip of the bypass and the closed page, a layer
  under which the page stays mounted, so what was typed is still there. A refused change (503 `maintenance_read_only` or
  `maintenance`) is handled centrally, by one message: a feature adds no toast, retry or handling of its own for these codes.
  While the cabinet is closed to the person, `MaintenanceLive` holds the live connection back (`holdLive` of
  `shared/realtime/live.ts`): a closed cabinet refuses a new one, so nothing knocks; it starts again, after a random pause,
  once the cabinet opens. `MaintenanceLive` stands before everything else of the shell that listens, so its effect runs first.
- **Downloads the server prepares** (templates, files of a job) go through `downloadFile(url, fallbackName)`
  (`shared/lib/download.ts`: fetch, `Content-Disposition` name, a temporary link) so the page knows when the file is
  ready. An export downloads nothing: it is ordered (below).
  `DownloadButton` (`features/admin/components`, its `download` is one of them) toasts the start and the end and stays busy meanwhile. Tests
  answer with `file(name)` (`test/server.ts`) and record saved files with `captureDownloads()` (`test/downloads.ts`).
- **Exports, imports and their jobs** (`shared/exchange`, ADR 0012; the page is the feature `exchange`): **`ExportButton` is the one
  control of every export** (Excel, PDF, CSV): a list gives it `run(format)`, which posts the order and returns the job. **Nothing is
  ever saved by itself**: `useFileOrder` (also behind «Підготувати PDF» of the sheets and the archive of a case) tells that the file is being
  prepared, and the person takes it on `/exchange` alone (the owner's decision of 2026-12-30). `useUnseenJobs` counts in the menu what ended
  and was not seen; `useSeenJobs` marks what a page shows and keeps «Новий» on it for the visit. `ImportWizard` is the one way of an import: the file, the check in the
  background, the report, the confirmation, the result; each step is a state of the job on the server, and the page keeps only
  its identifier in the view (`job`), so a closed tab loses nothing. `JobView` draws a job on both pages; it shows steps, never
  a percentage. A job under way is asked about every 2 s, growing to 10 s, and at once after the live hint `JobChanged`
  (`useJobChanges`). A new kind gets its name, page and stale query keys in `subjectOf` (`shared/exchange/jobs.ts`).
  `/exchange` is for the people of the organization (`requireMember`; `membersOnly` in the menu), not for guests. Tests:
  `src/test/jobs.ts` (`makeJob`, `makeImport`, `serveJob`, `exportAs`).
- **Session**: `authContextQuery` (`GET /api/v1/auth/context`: language, antiforgery token, user with permissions) is
  loaded by the root route. The antiforgery token is bound to the identity, so **after every sign-in, sign-out,
  password, photo or language change call `reloadAuthContext(queryClient)`**. Before signing in and after signing out
  (the menu, the photo step, a 401 that ended the sign-in) call
  `forgetSignedOut(queryClient)`: every query but the auth context, the remembered last page and an open question go, so
  the next person in the tab never sees the previous one's data (chat threads never go stale on their own). The 401 is
  handled by `endedSignInHandler` (`shared/session/signedOut.ts`), once for a burst: `forgetLocally` takes the person off
  the page first, then the context is loaded, and the sign-in page opens whether or not the server answered. A sign-out goes
  through `signOut` (`features/auth/lib/signOut.ts`): a server that does not answer keeps nothing of the person in the tab, and
  `SignOutPage` (`/account/sign-out`, in the first chunk; only with the history state of a
  sign-out asked for here, which names the account: somebody else who signed in meanwhile stays signed in) says so and repeats
  it — on `online`, every 15 s and on demand (audit WEB-08). Only the account is compared, a decision (review R6-C05): the
  same person who signed in again meanwhile is signed out too, the safe side. The other tabs still find the sign-in and keep
  their data on the screen, so the page tells the person to close them (review R6-D06). The `returnUrl` of a guard
  is the route without the organization's prefix (`returnPathOf`), which the router adds back. Guards in `app/router/guards.ts`
  (`requireReadyUser`: signed in with a photo; `requireUser`, `requireAnonymous`, `requireActivation`;
  `requirePermission(a, b, …)` lets a route through with any of the permissions, `adminPermissions` for `/admin`).
  Return addresses go through `safeReturnUrl`. The signed-in routes sit under `SignedInOutlet`: when the auth context
  loses the user (before the router leaves for the sign-in page) it renders nothing, and `useCurrentUser` falls back to
  the user it last provided (`SignedInUserContext`) for a page that re-renders on its own in between (one of its
  queries settled), so no page throws "The route needs a signed-in user".
- **Forms**: react-hook-form + `zodResolver`; build the zod schema inside the component with `t` so its messages are
  translated; `<Field>` gives the control its id / `aria-describedby` / `aria-invalid` through a render prop.
- **A form that changes a saved record** stands inside `EditedRecord` (`shared/ui`; review R11-E01) and sends the `revision` of the version it
  was given: an untouched form takes a newer version by itself, a touched one keeps what was typed. A page tells it by
  `useUnsavedChanges`, a form in a dialog by `useTouched`. A failed save asks `useEditedRecord()?.refused(error)` first; `StaleRecord`
  then says that the record was changed elsewhere and offers what is saved now. A form that stays open after its own save tells it
  `saved(…)`, or its own new version would look like somebody else's. Its tests expect `revision` in the body.
- **Pages** set the document title with `<DocumentTitle>` or `<PageHeader>` (React hoists `<title>`). A new page (another
  pathname) takes the focus to `#main` unless the page focused a field itself (`AppShell`); a dialog names itself by
  its title and description (`aria-labelledby`/`aria-describedby` in `Dialog`) and closes on a backdrop click only when
  the press also started there.
- Global UI services are module stores read with `useSyncExternalStore`: `toast(text, { tone })` (`success` by
  default, `error`, `warning`, `info`; a top-layer popover drawn inside the modal dialog on top, since everything outside
  a modal dialog is inert and its «Закрити» could not be pressed — the dialog is looked for when a toast is shown and when
  a dialog opens or closes: `Dialog` calls `modalsChanged()` of `Toast`, the browser's `toggle` and `close` events tell of
  the others; a region the same change took off the page is never shown, since `showPopover()` of it throws and would take the whole page down; a toast stays while the pointer or the focus is on it), `await confirm({...})`,
  `await confirmWithOption({..., option})` (a check box such as "also delete for…"; null when cancelled). `confirmText` is
  required: the button repeats the verb of the question, there is no «Підтвердити». A `danger` question gives the focus to
  «Скасувати», another one to its action (`data-initial-focus`, which every `Dialog` reads: React's `autoFocus` comes too
  early for `showModal`). An action that is easy to take back asks nothing: it runs with a busy button and a toast.
- **Dialogs** ask one short question: `title` is the question alone ("Скинути пароль?"), the explanation goes to
  `text` of `confirm` / `description` of `Dialog` (muted, smaller). A form inside a dialog ends with `DialogActions`
  (cancel first, the action last, right-aligned, full width on phones) so its submit button stays in the form.
- **Unsaved work**: an editor calls `useUnsavedChanges(isDirty)` (`shared/lib/unsavedChanges.ts`: the router's blocker and
  `beforeunload`); `isDirty` is asked at the moment of leaving, so a form that saves and then navigates marks itself saved
  (a ref) first.
- Loading data shows skeletons shaped like the content (`shared/ui/Skeleton`: `SkeletonTable`, `SkeletonList`,
  `SkeletonCards`, `SkeletonPage`, `SkeletonMessages`, `SkeletonText`, primitives `Skeleton` in a `SkeletonGroup`), not
  a spinner; `Spinner` stays only for a running action (a message being sent).
- Every outcome of an action (saved, deleted, failed, a rejected file, a form-level check) is a toast, never an alert on
  the page; inline `Alert`s are for explanations and results that are content (an import report, a
  signature verification, a file the signing wizard refuses to sign: too large or another checksum). Import and export
  report their start and end with toasts. Field errors stay under their fields.
- **The address bar shows only the section** (`app/router/sectionAddresses.ts`, installed before the router): an
  entry the router writes for an address with a parameter gets the section as its URL (`/documents/42/edit` →
  `/documents`, `/admin/users/42` → `/admin/users`) and the real location in `history.state.masked`, which React Router
  reads back on a reload and on back / forward; the address a page was opened at (a link from an e-mail) is masked at
  once, and a fragment link keeps the real location. Code that needs the real path reads the router's location, never
  `window.location`; e2e specs use `placeOf` / `expectPlace` (`e2e/support/places.ts`).
- List pages keep search, filters, sorting and paging in the history entry, not in the address bar: `useViewParams`
  (`shared/lib/viewParams.ts`, the `useSearchParams` API over `location.state.view`) survives reloads and back/forward
  and keeps the scroll position (typing a search or choosing a filter never jumps to the top; page links scroll up);
  an address that still has a query string is moved into the state once. `Tab`, `ButtonLink`, `StatCard` and
  breadcrumbs pass `to` through `viewTarget`, so `/documents?scope=AwaitingMe` opens `/documents` with that view; a
  plain `<Link>`/`navigate` to another page's view uses `viewTarget` too. (`DataGrid` sorts by `sortBy`/`descending`,
  `Pagination` by `page`/`pageSize`; `useListParams` in `features/admin/hooks`. Every grid offers 5, 10, 15, 20, 25, 50, 75 and 100 rows
  and starts at 10 (`pageSizes`, `defaultPageSize`): read the size with `pageSizeOf(params)`. A list loaded whole goes to the grid as `rows`, which sorts
  and pages it; a filter of such a list is `matchesWords` of `shared/lib/pagedList.ts`. A short column beside something
  else, or a list in a dialog, takes `Pager` or `PagedItems`: two arrows, ten items. The rules of a grid: "Design system".) `DatePicker` (`shared/ui`) takes and returns `yyyy-MM-dd`, accepts typed dates in the day-month-year order and opens a calendar popover.
- **Documents**: sending, archiving and restoring run at once (busy button, toast); withdrawing and deleting ask. The
  signing window stays open with the wizard's result until «Готово». The home page's figures count every organization of
  the person (`dashboardQuery` in `shared/api/dashboard.ts`, `organizations` says what each adds), so a card leads to this
  organization when it holds some of what is counted, else to the first one that does; the tab «Очікують на мене»
  names the others. Words follow the role: «підписати» only of a signature, else «погодити» and «ознайомитися»; the
  status `InSigning` reads «На розгляді». `RouteField` edits the route by stages and roles with buttons and selects alone, no
  dragging, and announces every move. A decision without a signature (`DecisionDialog`, the acknowledgement) sends the
  `submittedAt` of the card: a 409 closes the dialog, shows the server's message and reads the document again (`decide` in
  `DocumentPage`). `useRecordedView` tells the server once per opened card, never for the author. The register's filters
  are `RegisterFilters` with the `ExportButton`; history, views and comments have components and queries of their own
  (`api/documentCardApi.ts`). A document may have many signers: its signatures are paged grids over the whole width of the card
  (`DocumentSignatures`, `AnnulledSignatures`: the view parameters `signatures`, `signer`, `annulled`), the route
  (`SigningRoute`) shows ten at a time from the one the document waits for.
- **Integrations** (`/integrations`; `features/integrations`; `integrations.use` or `integrations.manage`): a tab each for one's own API
  keys, the webhooks and, with `users.manage`, the keys of the organization's people. They are «Ключі API», since «Ключі доступу»
  are the passkeys. A new key or secret lives only in the state of its tab (`SecretDialog`, closed by its button alone), never in
  the query cache.
- **Saved routes** (`/documents/routes`; `features/documents/lib/savedRoutes.ts`): stages, participants with their roles and optionally a
  signature format, kept to be chosen again; a document copies them and never follows the route later. `RouteField` is
  the one editor of a route (the document's form and the route's page), `RouteLine` / `RouteStops` the one drawing of it: a
  line joins the stages, photos laid over each other act at the same time. In the document's form four
  routes stand in the empty card (`quickOf`: the base ones of the organization first, then the person's own), the rest open
  in a dialog; choosing one replaces the route at once, without a question, and «Скасувати вибір» brings the former
  ones back until the form is changed by hand. People who may not take part are left out and named. The format is kept with a route only when it differs from the usual one of the file's type
  (`signatureToSave`), and a route never changes the format of a document that has signatures (it would annul them). A
  document starts from a route with the view parameter `route` of `/documents/new`; a copy with `copy` of
  `/documents/routes/new`. Shared ones are called base routes of the organization («Базові маршрути»): only holders of
  `documents.routes` make and change them (`canEdit` of each route; `RouteScope` is the choice they get, nobody else is
  asked). `/documents/routes` has a tab for them and one for the person's own (`scope`: `base`, `own`), and its one button
  creates a route of the tab in sight (`scope=base` of the form); an author of an organization without base routes sees no tabs.
- **Several documents at once** (tab «Очікують на мене» only; `useDocumentSelection`, `lib/selection.ts`): up to 50
  (`maxSelected`), kept over the pages and filters of the visit. `SelectionBar` offers an action only when every chosen
  document asks the same of the person (`askedOf`, `commonRole`). The browser takes them strictly one after another
  (`lib/inTurn.ts`): a pause of at most 10 s after a `Retry-After`, no attempt repeated by itself, and an ended sign-in or a
  lost connection ends the round; what failed is named with its reason and can be tried again.
  - `SeveralSigning`: first the list to read and a check box, then the key, **read once into this window's worker** and
    released when all are signed, on an unexpected failure, after 5 minutes of idleness (`keyIdleLimit`) and on leaving the
    key's step, the window or the page; it stays only for «Підписати решту». `signDocument`
    (`shared/signing/documentSignature.ts`) does for each what `SigningWizard` does for one — the turn, the same format,
    packaging and level as reviewed, the SHA-256 of the file and of the previous version, the signature, its upload, the turn
    given up: a check added to one goes into the other. The taxpayer number is confirmed once, before the first document. An
    upload whose answer was lost may have been stored: the next try is refused then, and the register shows the truth.
  - `SeveralDecisionsDialog` approves (one comment for all) or acknowledges, each document with its own row's `submittedAt`.
- **Types and own fields** (`/admin/document-types`, a section of the administration for `documents.types`):
  `TypeFieldsBuilder` edits the fields of a type, `DocumentTypeFields` draws them in the document's form
  (`shared/documents`, since a deal asks for them too); a value given under a field the type no longer has is shown on the card as it was given. The
  default route of a type is offered like any base route. Braces in a Lingui message are placeholders: a token of a number
  template (`{n}`) goes into a text as a value only.
- **Deadlines**: `shared/lib/deadlines.ts` counts Kyiv days, `DeadlineBadge` (`shared/ui`) shows one, `StageDeadline` and
  `MoveDeadline` stand on the card. The days belong to the stage: `RouteMember.daysLimit` changes only through `limitStage`,
  so everybody of a stage has the same. `/documents/overview` is a menu entry of `documents.manage`.
- **Sheet, protocol and the public page**: `/documents/:id/sheet` (a page to print with the file: signatures, decisions, the
  QR code) and `/documents/:id/protocol` are drawn by `PaperPage`: «Підготувати PDF» orders the server's PDF (not for a guest) and «Друкувати»
  opens the same PDF in a new tab (`openPrintable`), since the CSP has no frame to print from; Ctrl+P still prints the sheet
  on the screen alone. Its literal black and white
  are deliberate, since paper has no theme. `/verify` and `/verify/:code` (`VerifyDocumentPage`) stand outside the shell for
  anybody, signed in or not; the address bar shows `/verify` without the code. `LocalFileCheck` hashes a file in the browser
  and sends nothing. A PDF that carries signatures inside is another file than the registered one, and the text says so.
- **Viewing a file** (`shared/preview`): `FilePreviewDialog` opens a PDF in `PdfDialog` and the rest in `FilePreview` by
  `previewKind`: PNG and JPEG as an `<img>` of a `blob:` URL (never SVG; one whose header declares more than
  `maxImagePixels`, 64 million like the server's limit of a photo, is not given to the browser's decoder: `imagePixels`, security test S10-03), TXT, XML and JSON as text, CSV as a table — the first
  200 KB, 200 rows and 50 columns, and it says when it shows a part. The encoding is that of the byte order mark, else UTF-8,
  else Windows-1251. The bytes pass the same SHA-256 check as a PDF, and a file is never inserted as HTML.
- **Reading a PDF** (`shared/pdf`): `PdfDialog` (a `full` `Dialog`) → `PdfViewer` (page number, zoom, download, the pages
  one under another) → `PdfPage` (drawn only near the window). The caller's `load` gives checked bytes: the card's
  `readCheckedPdf` (download + SHA-256, `PdfError("changed")`), the signing window's own checked buffer. `pdfDocument.ts` is
  the only file that knows pdf.js: it loads it lazily, reads a **copy** of the bytes (pdf.js empties its buffer) in a worker
  it starts itself and always ends (`task.destroy()` does not end a worker given as a port), draws the page to a canvas
  with the text layer over it, and gives pdf.js the values of form fields that have no appearance of their own
  (`keepFormValues`: it would leave them out silently). A signer must never miss a part of a page: pdf.js skips what it
  cannot read without an error, so the file is read with `stopAtErrors`, `isComplete` checks after each drawing that the
  commands came to their end (`watchEnd`, review R6-D01: pdf.js draws what stands before an error and says nothing; it wraps
  the private `_renderPageChunk`, so after an update of pdf.js run `e2e/documents.spec.ts`: without the method every page is
  named as not whole), that no image
  or font failed — one over `maxImagePixels` is not decoded (R6-D04), and a page whose images have more than `maxPagePixels` together is not drawn at all (`pageImages.ts`, R6-E04) — and that every field value and annotation has its commands, and a page that lacks something is drawn from a
  second, tolerant reading and named in the viewer's alert (`DrawnPage.complete`). Scripts, links and fields are never active; a file with scripts or
  a dynamic form (XFA) says so. Scripts are looked for in the document, its form fields and every page (`isScripted`),
  never with pdf.js's `hasJSActions`, which takes every signature field for a script; a widget without an appearance
  counts as missing, except an unsigned signature field (review R6-C03). What the screen does not show is told too: layers
  that are off, annotations only for printing, embedded files (`layered`, `printOnly`, `attached`; review R3-C06), and the text
  of a layer that is off is left out of the text layer (`shownTextOf`), or a screen reader would read it aloud. `readsAlike`
  (`pdfAgreement.ts`) refuses what programs are known to read in two ways: what the strict reader refuses, a page tree whose
  `/Count`, `/Type`, `/Kids` or `/Parent` disagree (an exact copy of the root may be the parent: the IIT library writes one)
  and a stream with `/F` or `/DP` (R6-D03); it is a list, not a proof: the commands of a page are not compared (`docs/threat-model.md`, R6-E05). The plugin `pdfViewerFiles` of `vite.config.ts`
  copies the worker, character maps, fonts
  and image decoders into `assets/pdf/<version>/` — names without a hash, since pdf.js builds the addresses itself —, which
  the server answers with a CSP without network, so the page fetches those files for the worker (`useWorkerFetch: false`).
  Unit tests stand in for pdf.js; `e2e/documents.spec.ts` reads a real file (`e2e/support/pdf.ts`: a script, a field
  without an appearance, twelve pages; a damaged scan; pages an error cuts off; layers, print-only parts and embedded files).
- **Chats on touch screens** (`(hover: none)`): a tap on a message or its three dots opens its actions (one message at a
  time, the id in `MessageList`), Enter starts a new line. An unsent text is kept per person, organization and chat in the
  memory of the page only (`shared/lib/messageDrafts.ts`, forgotten by `forgetSignedOut`), never in the browser's storage.
  `/chats?with=<userId>` opens the one-to-one chat with a person («Написати» in a unit's staff). A guest of the organization
  sends the picked person's address with the identifier (`chatApi.openDirect(id, email)` in `NewChatDialog` and
  `ForwardDialog`): the server lets a guest begin a chat with a stranger only by the whole address. **An address alone begins
  no chat** (security test of 2026-12-28, S10-01: a new chat lets the other person, of another organization too, write
  here): the page creates one by itself only when the history entry carries the mark of a press in the cabinet
  (`state={startsChat}` of `shared/lib/startChat.ts` on the `ButtonLink`), which a link from outside cannot carry;
  otherwise it opens the chat that exists or asks with «Почати чат». A new link that begins a chat passes the mark.
- **A refused code** (authenticator, activation) empties its field and gives it the focus (`features/auth/lib/refusedCode.ts`);
  nothing is sent again by itself.
- **The discussion of a news** draws six levels in place, two on a phone; a deeper branch, or the one that holds the
  comment of a `#comment-…` link, opens on its own.
- **Administration**: `shared/session/adminSections.ts` lists the sections of the hub and who sees them; a person with a
  single section is led straight to it, and `useAdminCrumbs` leaves «Адміністрування» out of their breadcrumbs. Lists have
  no row actions: the row opens the record. «Скинути фільтри» (`ResetFilters`) stands in the toolbar while a filter is set
  and in an empty list. The import (`ImportWizard`) offers «Імпортувати» only after a check without errors. The requests of all users
  start with the open ones (tabs «Відкриті», «Призначені мені», «Усі»).
- **The news editor** has two verbs, «Опублікувати» and «Зберегти чернетку» («Зняти з публікації» for a published one), no
  check box; a line above them says that every user of the cabinet reads what is published. Everyone reads the news (no
  permission, the manual's chapter too); `news.manage`, a cabinet-wide permission, writes them.
- Admin users: accounts are created without a password (the user gets an invitation); "Скинути пароль" sends the user
  back through the activation; "Надіслати запрошення ще раз" for active accounts awaiting activation; status filter
  `AwaitingActivation`. No password is ever shown in the UI.
- **Main menu** (`app/layout/navigation.ts`): `home` + sections (`NavigationGroup`) rendered by `NavGroups` as an
  accordion: a page of a section opens it, until the user opens another; a page outside the sections (the notifications, the
  profile) leaves the menu as it was, and one opened first of all shows the first section (state adjusted while drawing, no
  effects); a one-item section renders as a plain link (the manual); the profile has no entry:
  the user's card (`UserMenu`) leads there; folded sections are `inert`. **Below 1024 px the burger is the only way to
  the menu** (the owner's decision of 2026-12-28: no bar at the bottom of phones, the same on tablets): the button «Меню»
  at the start of the top bar opens the drawer (`#app-drawer`, `popover="auto"`) with the same home link, sections and
  user's card as the sidebar, and a dot on it tells of unread chats and new files, which the folded menu hides. So nothing of the shell
  stands at the bottom of the window: pages, toasts and scroll paddings leave no room for a bar.
- **The desktop sidebar and its icon rail are one layout** (`AppShell.module.css`; `toggleSidebar` only switches
  `data-sidebar` on `<html>`, with `data-sidebar-moves` beside it for the time of the move: a window that changes its size slides nothing,
  review R16-06): the rail is the same accordion without labels, so collapsing moves no icon and switches
  nothing at the end. Everything moves by CSS transitions of one token (`--_sidebar-move`): the width of the contained
  panel, the shell's padding (the page is laid out along the way, its right edge stays), the indent of the open section,
  the user card. A new element of the sidebar keeps its icon centred at 2.125rem in both states, hides its label by
  opacity and never uses `display`, another alignment or a timer for the rail. Tried and dropped: sliding the page by a
  transform after one layout (its right side jumped off the screen at the first frame) and view transitions (dearer per
  frame, ghosts of the controls on the right). The e2e test "the sidebar collapses…" measures it.
- Unit type icons are stored as Lucide names (`UnitType.Icons` on the server); the client maps them to components in
  `shared/lib/unitTypeIcons.ts` — add a new icon in both places. Module names: `moduleNames` in `shared/i18n/display.ts`;
  audit event names: `auditActionNames` (context `audit`).
- **An event of the audit log has a page of its own** (`AuditEventPage`, `/admin/audit/:trail/:id`; the trail is `platform` or an
  organization's code), one for every kind of event: a press on the row opens it. It tells who, when and from where, then
  what changed (`features/admin/components/AuditChanges`): a table per entity (field, before, after). Of a changed entity
  only the changed fields stand there until «Показати всі поля»; the server sends whole entities, `null` for an empty value,
  `***` for a masked one. The names and the address of an event are in `features/admin/lib/auditEvents.ts`; entity states
  are `msg` descriptors with context `audit`.
- After a language change, queries other than the auth context are invalidated: some data comes translated by the
  server (permission titles, role and unit type names).
- **Signing** (`shared/signing`): `SigningClient` (typed worker client; worker messages are Ukrainian and translated
  through a table in `client.ts`), `SigningWizard` (document or local files; for a document the signing session gives the format, packaging and
  level the author chose for the route, so its signing is ONE step: the file's check and the signing turn, the key form,
  «Параметри підпису» folded, «Підписати», enabled only with both the checked file and the turn; local files keep three steps,
  with the format in sight and the rest under «Додаткові параметри»), `KeyPanel` (file, password and the folded «Надавач і
  сертифікати», which opens after a failed reading), format rules in `formats.ts`
  (`routeFormats(pdf, kept)`: the formats a route may take — the cumulative CAdES, PAdES (a PDF only) and ASiC-E, plus
  the XAdES or ASiC-S an earlier version set for the route; `levels`, `asLevel(format, value)`, `levelName`,
  `signatureName`, `breaksChain`, `isXmlFile`, `packagingsOf(format)`, `effectivePackaging(format, packaging)`,
  `packagingProblem(format, packaging, count, xml)`: why a choice cannot be signed, never a silent change of it),
  `SignatureChoice` (every format, type, level and algorithm of a qualified signature: the format
  — a `Select` «Оберіть, у якому форматі підписати документ», ASiC-E first for files, «(рекомендовано)» (off in the document editor: `recommend`) and a
  tip —, «Алгоритм підпису», «Розміщення підпису» — detached/enveloped for CAdES and XAdES alike (XAdES enveloped puts the
  signature inside the signed XML document, so it takes exactly one XML file: otherwise `packagingProblem` gives the
  field's error through the `packagingError` prop and the wizard's «Далі» / the editor's saves are disabled), or the
  CAdES/XAdES inside an ASiC container («Формат підпису в контейнері»), which follows from the level —, «Рівень підпису»: the CAdES levels `XL-CSK` `XL` `C` `T`
  `BES` or the baseline `B-LTA` … `B-B`, highest first); the algorithm is the signer's choice when signing
  (`AlgorithmField`, also on a document's key step), never part of a route nor sent to the server,
  the checks of the signed version a signature is added to in `previousVersion.ts` (pure: the worker passes the
  library's functions in; Vite bundles it into the worker; `checkPrevious` is async). A signed PDF is read through its
  cross-reference as a viewer reads it, never by searching its text: `pdfStructure.ts` (`PdfParser` without recursion,
  `PdfFile`: `startxref`, tables, cross-reference streams with PNG predictors, `/Prev`, hybrid `/XRefStm`, object
  streams, Flate through `DecompressionStream`; `PdfUpdate`: what follows a signed version, byte by byte, every object
  listed exactly where it stands, the revisions a viewer reaches from the last `startxref` of the file; `PdfBudget` with the server's `PdfLimits`, a deadline and the objects built once per reading — no object may lie inside another; its revisions, references and the memory it keeps bounded, every comparison of the rules counted, a `/Length` by reference only an integer object, never a stream nor a cycle; the header at byte 0, the last `startxref` within the last 1024 bytes followed only by its offset, `%%EOF` and white space, no linearization claiming the whole file — its numbers read in any real form, a `/L` that is no whole number refused, R3-X02: `checkFileEndsAsViewersRead`, reviews R3-W01–W04; a number a newer section frees while an older one defines it is free, but its newest definition in use is kept (`PdfFile.everUsed`, `lastDefinition`, `lastInUse`: PDFium frees nothing for a classic table's free row, whatever its generation (R6-Z05); a cross-reference stream's free entry does free it there, the reading keeps it in both cases), a definition after the newest signature changes it and keeps its generation (R6-Y02), and the references of the file and the objects laid side by side take it too, its object stream opened (`scanReferences`, `checkAlone`, R6-Y01, R6-Y04); every trailer after the signed version keeps a direct integer `/Size` never below the signed version's and above every number in use (`trailersKeep`, R6-Y03); a hybrid file read by its `/XRefStm`, refused when its table places a number elsewhere or the stream frees it (`PdfFile.merge`, R3-X01), or when the table frees a number its stream places and anything refers to it (`checkFreedByTable`, R6-A02: pdf.js keeps the table's row); none of the structures known to send pdf.js to rebuild the cross-reference from the text of the file — an object stream of a generation other than 0, a slot of one that is not exactly one value though no entry names it (`readSlots`, R6-A01), a reference of another generation than its object's, object 0 in use and the rest of the list in the root guide, with the three forms of common writers it takes (R6-D02: `/Extends`, a reserved row `0000000000 00000 n`, generation 65536 of object 0): `checkGeneration`, `checkHeld`, `checkReferences`, `checkCatalog`, `checkReadAhead`, R6-Z01; the list is what pdf.js's source shows, not a proof, so an update is also refused when its raw bytes hide an object or a trailer such a rebuilding would find: `checkNothingHidden` (only the update's bytes: what the signed version hides is not searched, since real files hold such bytes, so there the list alone protects, R6-B02); no array spread into a call: `pushEach`, R6-X03) and `pdfSignatures.ts`
  (`readPdfSignatures`: the signature dictionaries a viewer reaches, the time-stamps and whether the newest signature
  covers the file but its B-LT/B-LTA data, by the server's `PdfIncrement` rules — validation data may add only what a
  `/DSS` reaches: `servesTheStore`, R3-X01; `agreesWithLibrary`; the XMP metadata of a time-stamp's update compared by `pdfMetadata.ts`, a small XML reader of its own: the worker has no DOM; linear in the XML and within the reading's deadline, R6-X01). Anything it
  cannot read gives `readable: false`: signing refuses it (`unreadableStructure`) and `VerifyPanel` shows «Будову PDF не
  вдалося перевірити» (`VerifyResult.structureUnchecked`) instead of «Підписи дійсні». Their tests write real PDFs with
  `src/test/pdf.ts` (`PdfBuilder`: cross-reference offsets, signers, validation data, time-stamps;
  `compressedDocument`: object and cross-reference streams, hybrid files, predictors). `src/test/pdfParity.ts` writes the files of `tests/fixtures/pdf-parity`, which the server's `PdfParityTests` decides too (its `manifest.json` names both verdicts; `ODC_UPDATE_PDF_PARITY=1 pnpm vitest run src/shared/signing/pdfParity.test.ts` writes them again, otherwise the files must match the cases), and `pdfRealSamples.test.ts` reads the real PAdES samples of `tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed` (skipped without them, failing then when `ODC_SIGNING_SAMPLES` names `signed`; review R6-N02). `isCumulative` (there) names the formats whose next signature
  is added to the newest signed version: CAdES, PAdES and ASiC-E. The library appends nothing to XAdES and ASiC-S
  (`CtxASiCAppendSign` answers "not supported" for ASiC-S), so on their routes every signer signs the document itself
  and the server sends no base version.
  The worker (`eusign.worker.js`, plain JS under `// @ts-check`: `pnpm typecheck` checks it against its JSDoc) is
  bundled by Vite (`new Worker(new URL(...))`) into `assets/workers/`, which the server answers with a CSP of its own
  (`script-src blob:`, `connect-src 'self'`). The IIT library stays in `ODC.Web/wwwroot/lib/eusign` (17 MB, served
  compressed by `MapStaticAssets`; the server's fallback of the trust list lives there too, never fetched by a
  browser); `vite.config.ts` builds the SHA-256 of its scripts from `ODC.Web/Native/iit/manifest.json` into
  `__EUSIGN_LIBRARY__`, and `libraryIntegrity.ts` fetches every script, checks them all and only then runs them from
  `blob:` URLs of the checked bytes (a mismatch stops the worker before any key is read). The trust list is the
  server's (`/api/v1/eusign/providers`, `/certificates`: the list its operator approved, so it is not built in):
  `trustList.ts` (`readTrustList`) checks each file against the SHA-256 the server sends as its entity tag
  (`TrustList.ETag`; a weak `W/` tag of a compressing proxy is read too) before the worker hands it
  to the library, and refuses a file without one or with other bytes (review R6-V02). The signing session answers 403 `tax_number_required` for an account without a
  taxpayer number; the wizard shows it before the key form and reads no key. Before a signature the server keeps (a
  document's, a copy of files) the wizard binds the number (`taxNumberConfirmation.ts`, review R2-V01):
  `POST /api/v1/signing/tax-number/challenge`; unless `confirmed`, the wizard shows the statement whole in
  `TaxNumberStatement` (a dialog: the text in a `pre`, «Заяву прочитано, підписую саме її», «Підписати заяву»
  disabled until ticked; reviews R2-W02, R3-W06, R6-W01) — `statementText` decodes `data` as strict UTF-8 and refuses
  text that does not encode back to the very bytes (`TaxNumberStatementUnreadable`) —, and only after the person agreed
  the read key signs those bytes as an enveloped CAdES-BES (`odc-tax-number-confirmation.txt`) and `POST …/confirmation`
  sends it; declining (`TaxNumberStatementDeclined`) signs nothing: a document is not signed (a warning toast), files
  are signed without a copy and the result says why; a refusal stops a document's signing with the
  server's message (a copy of files is then refused by the server, the signed file stays to download). A platform
  administrator enters their own number in the profile (`ProfilePage` «РНОКПП», `PUT /api/v1/profile/tax-number`,
  `canEditTaxNumber`); the check digit is `shared/lib/taxNumber.ts` (the user card uses it too).
  **What the key and the signature show**: the worker returns every certificate of a read key
  (`KeyOwner.certificates`: usage bits, key type, serial, issuer, validity, the DER) and `KeyPanel` lists them under
  «Сертифікати» (`certificates.ts`: «ЕЦП» / «Неспростовність» / «Протоколи розподілу ключів (ДСТУ 4145)», the file name
  `EU-<serial>.cer`, a click downloads it) with «Що таке сертифікат?»; `verify` returns per signature the signer,
  country, key type, level, qualified / QSCD / seal and which time-stamp confirms the time (`VerifiedSignature`), plus
  the container's packaging, kind and ASiC type. `signatureRows.ts` turns them into rows (Підписувач … Сертифікат;
  `containerName`, `levelTitle`, `timeRow`) and `protocolDocument` into the protocol; `SignatureReport` shows the rows
  and downloads `<name>_Validation_Report.pdf`, written in the browser by `pdfWriter.ts` (`buildTextPdf`: text
  pages with Manrope embedded whole, read by `trueType.ts`, with the widths and the `/ToUnicode` map of the glyphs used;
  loaded only on click). Their tests: `certificates.test.ts`, `signatureRows.test.ts`, `SignatureReport.test.tsx`,
  `pdfWriter.test.ts` and `trueType.test.ts`, which also writes small TrueType fonts (`src/test/trueTypeFont.ts`:
  character maps of formats 4 and 12, optional tables, names of every platform, broken tables). The wizard verifies what it signed
  (after the key was released) and shows the report under its result; `VerifyPanel` shows it for checked files (it checks
  by itself once a file is chosen, only the latest run's answer counts).
  Keep the order: key read only on the last step, released after signing / a refused upload / going back / closing /
  leaving; a signing that failed before a signature existed keeps it for another try. The private
  key and its password never leave the worker.
  **The taxpayer number is shown from the start**: `TaxNumberStatus` (above the steps of `SigningWizard` in every mode:
  files, a document) says «Підтверджено», «Не підтверджено» or «Не вказано» and what to do about it; `TaxNumberBadge` is
  the same label in the profile. The profile's query lives in `shared/session/profile.ts`.
  An account without a taxpayer number is offered no copy (the check box is not there) and `/signing` shows no
  «Мої підписані файли». `SignatureReport` is the sheet of signatures: a row for each (a scalloped
  seal with the initials, the name, the organization, the time, «Є зауваження» when a fact warns) that unfolds in place
  (`details`, several may stand open) into everything the certificate and the signature tell; no slider and no second
  column. Ten rows a page, with a search and «Із зауваженнями» once there are more; a single signature is shown whole. The
  wizard passes the serial number of the certificate it signed with (`ownSerial`): the sheet opens at the page of that
  signature and marks it «Ваш підпис» (the last one, if the person signed twice). The protocol is the stub under the last
  perforation. The sheet stands outside the `role="status"` of the result, which announces the outcome alone.
  `/signing` (`features/signing`): `SignedFiles` is a `DataGrid` of 10 rows (its page in the view parameter of its own,
  `pageParam`; nothing while nothing is kept), folded under them `SigningSupport` explains the key, the formats (`FormatScheme` draws where each keeps the signature), the
  levels and the algorithms, `SigningSecurity` the way of one signature and who sees what. Their texts follow the law: a file
  key makes an advanced signature (УЕП) based on a qualified certificate, never «кваліфікований» (КЕП), and no format is
  "required".
  Only file keys for now: hardware keys (tokens, smart cards) come later and need a paid IIT license, so nothing of them is
  here yet (`src/ODC.Web/Native/iit/README.md`, "Hardware keys: later"), and the texts say they will be added later.
- **Manual** (`features/help`, routes `/help` and `/help/:topicId`, a topic or a chapter): a user guide, not technical
  documentation. It is a docs-style site inside the cabinet: its route sits outside `AppShell` (no cabinet sidebar) but behind
  `requireReadyUser`, so only signed-in users see it. `HelpLayout` has the contents (`HelpNav`: a chapter's title opens its
  page, the button beside it unfolds its topics; below 1024 px the same list in `HelpDrawer`, a modal dialog), the search
  and "Повернутися до кабінету", which opens the last cabinet page with its view (`shared/lib/lastPage.ts`: `AppShell`
  remembers it in sessionStorage; unsafe or unknown addresses fall back to `/`). The review its design and rules come from:
  `docs/reviews/2026-12-23-manual.md`.
    - `lib/contents.ts`: chapters → topics (id, title, `summary`: one sentence of at most 110 characters that does not repeat
      the title, icon of a chapter, required permissions); `topicPath` (topics and chapters), `neighboursOf`, `findEntry`,
      `findChapter`, `requiredPermissions` (a topic without permissions of its own needs its chapter's: the lock of the
      navigation and the page's badge both use it). A module's chapter has the permissions of the module's route
      (`app/router/router.test.tsx` checks it, and that the administration chapter matches `adminPermissions`). Pages stay
      readable without the permission; only a missing one is marked (`LockMark`, `<Access>`), never "available to you".
    - Pages: `HelpHomePage` (the search, the pages to start with, a card for every chapter), `HelpChapterPage` (the topics with
      their summaries), `HelpTopicPage` (breadcrumbs, title, summary, badge, text, the way to the support, previous / next).
      "On this page" is built from the `h2`s and shown from three of them: a column from 1280 px, a folded panel above the text
      below. A new page takes the focus to its title, a link to a section to that subheading.
    - One page per topic: `content/uk/<topic-id>.tsx` and its English twin `content/en/<topic-id>.tsx`, each exporting
      `Content`. `lib/pages.ts` loads them lazily (`import.meta.glob`), only in the reader's language.
    - Building blocks from `components/Manual.tsx`: `<Ui>` (a label to press or fill, exactly as on screen; semibold),
      `<Steps>`, `<Ref to>` (without a text of its own it reads as the page's title), `<Related topics>` (last on a page),
      `<Table caption columns>` with plain `<tr>` rows (`<th scope="row">` where the first cell names the row; on phones every row
      becomes a block), `<Faq>` with `<Question title>`, `<Kbd>`, `<Code>`, `<Tip>` / `<Note>` / `<Warning>` (never the cabinet's
      `Alert`), `<Figure name alt caption>` (`images/<language>/<name>.webp`, its size from `images/sizes.json`).
      Subheadings are `h2` only (the topic title is the `h1`). The roles page is built from `GET /api/v1/permissions` and
      `/permissions/system-roles` (`RoleReference`).
    - **How a page is written.** One page answers one question, one fact has one owner: elsewhere a sentence with a link. The title
      and the summary stand above the text, so the text does not repeat them and starts with a sentence, never with a picture or
      a table. Sentences of 8–15 words, never over 25; the condition before the action; one action per step, 2–7 steps, then what
      the person will see. Three facts or more about each thing are a table, fewer a list. At most one or two callouts a page,
      `Warning` only for a loss that cannot be undone or for security. A message of the cabinet stands in «…», not in `<Ui>`, with
      what to do about it. No server mechanics (hashes, retries, how an attack is stopped) unless they change what the person does. A
      thing is called by its name, never by its place or look («кнопка праворуч»): a phone lays it out otherwise. Every label,
      number and permission is checked against the code; English is written anew from the same facts, not word for word.
      `alt` says what the picture shows (60–150 characters), `caption` what to notice.
    - Search (`HelpSearch`, Ctrl + K or ⌘ K; no single-character shortcut): `lib/search.ts` indexes the pages by rendering them
      hidden once (after both permission queries: a test that opens the search mocks them), ranks titles, subheadings,
      summaries and texts and leads to the section; `lib/searchWords.ts` holds the light stemmer of both languages, the stop words, the
      synonyms (what people type → what the manual says: add a word people use there, not into a page) and the typing mistakes allowed.
    - Screenshots, all in one command on the server of the end-to-end tests: `pnpm build && pnpm e2e:server`, then in another
      terminal `node scripts/help-demo.mjs [name …]`. It fills the demo data from several people once per database and runs
      `scripts/help-screenshots.mjs` (headless Edge/Chrome over the DevTools protocol, both languages, light theme, WebP) as the
      administrator, then as the author of a request. A picture shows the part the page writes about, not the window: the page without
      the menu in a 1024 px window (`wide`: 1360 px for lists), at two pixels per CSS pixel. Look at every new picture and
      compare it with its `alt`.
    - Update both languages when a feature changes. `contents.test.ts` checks unique ids, chapter order, the summaries, that every
      `<Ref>` and `<Related>` points to a page, the `h2`-only structure, and that both languages have the same figures and
      subheadings and every picture is used; `help.test.tsx` covers the layout, the pages and the search.
- Texts: Lingui with Ukrainian source texts — ``t`Зберегти` `` / `<Trans>` from `@lingui/react/macro`, ``msg`…` `` for
  module-level descriptors, `msg({ message, context })` for the same word with different meanings. A number followed by
  a noun goes through `<Plural value one few many other>` (Ukrainian has all four forms, English one/other); a
  "label: {n}" text needs none. Dates in Kyiv time
  through `shared/i18n/format.ts`, enum names through `shared/i18n/display.ts`.
- TypeScript: JSDoc on every exported and inner function, component and props member; function components, named
  exports, `@/` imports across folders.

### Documents and what surrounds them

- **Features**: `documents` (cards, routes, types, templates, journals, resolutions, acquaintance, import, seals), `casefiles`
  (`/case-files`, the acts of destruction, `/case-files/long-term`), `contracts` (`/contracts`), `counterparties`
  (`/counterparties`), `appeals` (`/appeals`, its report, `/admin/appeal-topics`, `/admin/non-working-days`; the
  requests to the support stay `tickets`), `deals` (`/deals`, below), `external` (the public pages `/sign`, `/sign-file` and `/about-emails`, without a guard). What two of them need is shared:
  `shared/contracts` (the card and the form of the terms), `shared/absences`, `shared/preview` (a file on the screen), `shared/push`,
  `shared/lib/edrpou.ts`. `documents` never imports `casefiles`: both use the query key `["case-files"]`.
- **Deals** (`features/deals`, «Угода»; `/deals`, `/deals/:id` with the sections documents, discussion, members and timeline
  in `?tab=`): no route guard, since a guest without any permission is in a room too; the server decides, and the buttons follow
  `canLead`, `canOffer`, `canAccept` and the like of its answers, never the permission alone. The chat comes from the chats:
  `app/pages/DealRoomPage.tsx` hands `Conversation embedded` to `DealPage`, so neither feature imports the other; a chat with
  `dealRoomId` is neither renamed nor left from `/chats`. The register is of one organization, `DealsElsewhere` lists the
  others. The server names no duty for the rooms: `AppShell` asks `dealPlacesQuery` (`shared/api/dealRooms.ts`) for whoever
  lacks `deals.manage` and adds `Duties.deals` itself. Every key begins with `"deal-rooms"`.
- The keys of what belongs to a document begin with `"documents"`, so `refreshDocuments` and the notifications read it again.
- **The editor saves step by step**: the draft, its annexes (`StagedAnnexes`; those of a saved document change at once in
  `AnnexesEditor`), the terms of a contract, the composed file, and only then the sending. A failure in between leaves the draft.
- **Several documents**: the annexes that wait for the person join the same window (50 at most, annexes included); a document is
  never split from its annexes, and the register offers no seal on several documents at once. `SigningWizard` has a variant `seal`;
  a session of the other kind stops before a key is read.
- **Conditional stages**: `lib/stageConditions.ts` previews the server's decision in the form and asks before a sending that skips a
  stage; the server alone decides, and what the page does not know is shown as depending on the document's data.
- `DocumentTextEditor` has exactly the formats the server's sanitizer and PDF writer know: a new one goes into all three.
- A snippet of the search is plain text with U+E000 and U+E001 around the hits: `TextSnippet` makes the marks, never HTML.
- The button of an acquaintance opens once the file was seen in this tab (`lib/openedFiles.ts`): a guide, not evidence.
- **Anybody signs a file of their own** at `/sign-file` (`SignFilePage`): `SigningWizard` with `visitor` asks nothing about a person, keeps no copy and
  takes `visitorSources`; whoever holds `signing.use` is led to `/signing`. `publicSigning` of `signingPageInfoQuery` says whether it is on.
- **An invited person's visit** is another identity: the page reads its session again after the code, `shared/api/client.ts` keeps
  the antiforgery token such a request brings, and a 401 there never ends the cabinet's sign-in (`endsSignIn`).
- **Push**: `push-worker.js` is registered only when the person turns the notifications on, under a policy of its own without
  connections. `Clear-Site-Data` of an ended sign-in removes the subscription; `renewPush` subscribes again when the same person
  signs in, by the cookie `__Host-odc.push` (a digest of the address). Signing out removes both.
- No text says that a signature is recognized in the EU, that a pack's form is approved, or that an imported signature was
  accepted by the cabinet.

## Design system

- **The person's own colours** (`ColorsCard` in the profile: ready sets, the four fields folded under «Власні кольори» unless
  the palette matches no set; kept in the profile: `PUT /api/v1/profile/colors`, read as
  `user.colors` of the auth context): four colours per theme (accent, page, cards, text; null = the cabinet's own).
  `shared/lib/palette.ts` derives every `--ds-color-*` token from them (`tokensOf`) with the contrast below and says what
  is wrong with a palette (`paletteProblems`: a code that is no colour blocks the save, a poor contrast only warns — the
  warnings show under the fields once the person saves, and a confirmation asks before such colours are kept); `shared/lib/interfaceColors.ts` puts the tokens on `<html>` (`showColors`
  from `authContextQuery`, `previewColors` for unsaved ones, `applyColors` from `setTheme`) and keeps them in
  `localStorage` (`odc-colors`) for `public/theme-init.js`; signing out removes them. So a component takes colours only from
  the tokens, never from `data-theme` or `--ds-gray-*`; a new colour token of the themes belongs in `tokensOf` (and its
  test) too, and a ready set in `features/profile/lib/palettes.ts` (its test checks the contrast).
- Contrast: `--ds-color-text-subtle` keeps at least 4.5:1 on the background and surfaces, `--ds-color-border-field`
  (text fields, code boxes) at least 3:1 — check a new token in both themes.
- **One size of controls** (the owner's decision of 2026-12-29: that of the audit log's toolbar): buttons, fields, selects,
  dates, rows of the menus and chips are `--ds-control-height` high (2.25rem; 2.75rem wherever the pointer is a finger), with
  `--ds-control-radius` and `--ds-fs-md`. There are no small, large or compact variants, so no component has a `size` or
  `compact` prop: never bring one back, change the token. `Select fit` only makes the select as wide as its text, in a toolbar.
- Text sizes come from `--ds-fs-*`: `md` (14 px) for everything one works with — controls, tables, the menu, cards —, `sm`
  (13 px) for hints and captions, `lg` (16 px) for text that is read (a news, the manual) and for headings of cards. The
  smallest is `--ds-fs-2xs`, 11 px, only for counters. Layers come from `--ds-z-*`, text on a danger fill from
  `--ds-color-on-danger`. Nothing clickable is smaller than 24 px (WCAG 2.2).
- **One backdrop** (`global.module.css`): `dialog::backdrop` and that of a sliding menu (`data-drawer`) darken the page and
  blur it (`--ds-backdrop-filter`). A component writes no backdrop of its own; only a picture viewer darkens it further.
- **The further filters slide** (`FilterBar`): the panel unfolds under the row and folds back; folded, it is `inert`.
- `SearchInput` reports a typed text after a pause, but never while a navigation is under way (`useNavigation`), and waits
  anew after every click: a late search would cancel the opening of a chosen row and bring the person back to the list. It therefore needs a data router in tests (`renderPage`).
- A date in a table cell is `formatDay` (25.10.2026), the moment in its tooltip where the time matters; `formatDate`
  (25 жовтня 2026) is for texts and cards.
- **A grid is a table at every width** (`DataGrid` of `shared/ui`; the owner's decision of 2026-12-27: rows never become
  cards). From 320 px it scrolls sideways by swipe inside its own frame — edge shadows show that there is more
  (`shared/lib/scrollEdges.ts`), and the frame, named by `caption`, takes the keyboard's focus while it overflows —, and
  the page itself never scrolls sideways. The row's title (`primary`) stands first and stays in sight meanwhile, and so
  does the column of a row's buttons at the other side; what takes the focus in a column between them comes into view
  beside them, never under them (`--stays-before`, `--stays-after`, measured by `watchScrollEdges`: WCAG 2.4.11). Its
  rules reach only its own rows (child selectors), so a table in a dialog opened from a cell keeps its own look.
  **The heading stays in sight while the page scrolls** (the owner's wish of 2026-12-29), under `--ds-sticky-top`, which the
  shell sets to the height of its bars and a dialog to 0. It is CSS alone: `thead` is `sticky`, and the area scrolls one way
  only (`overflow-y: clip`), so it follows the page. An ancestor with `overflow: hidden` or `auto` breaks it: cut with
  `overflow: clip`. A browser without areas of one direction lets the heading scroll away.
- **Every list of records is paged and every column sorts.** A grid whose list the server pages takes `result` and
  columns that name the API's `sortBy` value (`sortKey`: `GridColumn`); one that got its list whole takes `rows` and
  sorts and pages it by itself (`sortValue`: `ListColumn`; `shared/lib/sorting.ts` compares texts by the Ukrainian
  alphabet, and nothing sorts last). The types refuse a column that says neither: one that truly cannot be sorted gives
  the reason in `unsorted`, the column of a row's buttons is `actions`. A new column of a server-paged grid therefore
  needs its `sortBy` on the server, with a stable tie-breaker; where an order would tell what the reader may not see
  (masked taxpayer numbers, titles of documents out of their reach) the column stays unsorted or sorts by something
  else. `pageParam` names the page's view parameter when a page has two grids, which then keep an order of their own
  too (`gridParamNames`); a grid in a dialog keeps its view itself (`state` of `useGridState`, `shared/lib/gridView.ts`)
  and pages with two arrows. A short list on a card or in a dialog that is no table pages by ten with `PagedItems`.
- **A cell is one line.** A longer text ends in an ellipsis and gets a tooltip with the whole of it
  (`shared/lib/cutText.ts`); `width` is the widest a column is before the person resizes it. Every heading has a handle
  on its edge — pointer, finger or arrow keys; a double click or Enter fits the content — and the widths
  (`shared/lib/columnWidths.ts`, 5.5 to 80 rem) last for the visit in the page's memory, never in the browser's storage.
  A press on the handle never sorts.
- **The whole row opens its record.** `GridPrimary` is the one real link of a row: it looks like a title, not like a
  link, the row is the pointer's target (Ctrl, Shift or the wheel open a new tab), the link the keyboard's and a screen
  reader's. No other cell links anywhere: what a cell used to lead to is reached from the opened record. Buttons, check
  boxes and handles inside a row never open it, and a grid whose rows lead nowhere has neither the pointer nor the
  hover. So a grid has no column «Відкрити». `end` right-aligns a column of numbers; `emptyAction` is the way on from an
  empty list («Скинути фільтри», the first item); `Pagination` shows nothing while everything fits on the smallest page.
- Words: «підписант», «кабінет» (not «система»), «електронна пошта», «застосунок-автентифікатор», «Довірчий список»,
  «надіслати на підпис», «Статус» (never «Стан»); of a signature: «формат» (CAdES, PAdES, ASiC-E), «рівень» (CAdES-T, B-LT), «розміщення» (detached,
  enveloped), «тип» only for «кваліфікований» / «удосконалений», a certificate is «кваліфікований» or «некваліфікований», the CA is
  «надавач», «ЦСК» only inside the proper names of two providers; «Ви» is capitalised, the apostrophe is straight. English: "email", "taxpayer ID",
  "Could not …". A button names its action, an event of the audit log what happened («Роль змінено»).
- Words that are easily mixed up: «сеанс» ("session") is a sign-in that stands on a device, «вхід» ("sign-in") only the act of signing in,
  never «сесія». «Звернення громадян» ("citizens' appeals") is the section of the organization, «звернення до підтримки» ("support
  request") what a person sends to «Підтримка»: a notification, an e-mail or a search result that stands alone says which. «Доручення»
  ("assignment"), never «резолюція» (one sentence of the manual explains it). An appeal has a «тема» ("topic", a list the organization
  keeps; never «тематика») and a «короткий зміст» ("subject"). «Підписант» in the interface, «підписувач» only on the sheet of
  signatures and in the verification protocol.
- English of the records: «контроль» "tracking", «ознайомлення» "acknowledgement" (a round: "acknowledgement round"), «відхилено»
  "Declined", «номенклатура справ» "file plan", «справа» "file" (what lies in it is then "documents" or "content", never "files").
- **What is chosen is light, what acts is ink**: the current entry of a menu takes `--ds-color-surface-3`, the current tab the sheet
  `--ds-color-selected`, a chosen card (`Segmented`) an ink frame and a check mark, a chosen option of a `Select` its check mark. The
  ink fill is for the primary button and for what waits for the person, so it is the one dark place of a page; only controls the
  size of a glyph (a check box, a day of the calendar, an editor's tool, an icon to pick) keep it as their chosen state.
- Monochrome style of the cabinet's own, Manrope (fonts in `shared/styles/fonts`), Lucide icons (`lucide-react` through `<Icon>`).
- A page that fills the window (the chats) sets `data-fill` on its root: the shell gives it what the organization's bar
  leaves. A name that may hold its own «…» goes into a quoted text through `insideQuotes` (`shared/lib/quotes.ts`).
- An address of something that does not exist or is out of reach shows an `EmptyState` with the way back
  (`loadErrors: "refusal-is-content"` + `isRefusal`), never an empty page with a toast.
- **Hierarchy of a page**: the title is `--ds-fs-3xl` (22–26 px), its subtitle plain muted text, left out when it would only
  repeat the title. The home page has the same `PageHeader` as every other (the greeting is its title, `documentTitle` its tab).
  Figures (`StatCard`) are compact: the number first, a quiet icon in the corner, «0» muted; `inverse` marks only what waits for
  the person. Tabs carry no icons unless they are two or three. A state that is usual (`Активний`, `Працює`) is an outline badge,
  and so is a finished one («Підписано», «Погоджено»: `success`); the filled one is for what waits or warns. Counters of zero are not drawn on cards.
- A hovered choice that is not chosen (`Segmented`) only takes a tint: a frame there reads as «chosen».
- **A person is addressed in the vocative** (`addressName` in `shared/i18n/vocative.ts`: «Добрий день, Олександре!»): a name whose
  form is not in its list is left out («Добрий день!»), never guessed nor put in the nominative.
- A link names what it opens («Усі документи», never «Усі»); a button starts with a verb («Створити нові коди»).
- A filter that is on or off is `<Button variant="secondary" pressed={on}>`: on, it takes the light highlight and a check
  mark in place of its icon, never `variant="primary"`. A busy button (`busy`) is `aria-disabled` and ignores presses, so
  the focus stays on it: a test asks `toHaveAttribute("aria-disabled", "true")`, not `toBeDisabled()`.
- Buttons: one `primary` per screen. `danger` is filled and stands only in the dialog that asks; a destructive button on a
  page is `dangerQuiet` (its outline). `PageHeader` puts its primary button first where the buttons wrap on phones and
  makes a long title (over 48 characters) smaller.
- `Field` shows the error right under the control, above the hint.
- Buttons and button-like controls have the "ink" hover (only under `@media (hover: hover)`: a tapped one would keep it): a `::before` fill of the theme's contrast colour fades in
  (opacity, `--ds-hover-duration`/`--ds-hover-ease`; compose `ink` from `shared/styles/ink.module.css`). Hover shadows
  transition with the same tokens — add `box-shadow` to the `transition` of anything that gains a shadow. Inverse
  surfaces flip the fill colours (`data-inverse`). Inputs show focus with the border only, and not even that when a page put
  the focus there by itself (`shared/lib/quietFocus.ts`: `data-quiet-focus` until the first key or press; Tab always shows
  it). The ring of `global.module.css` stands in `:where()`, without weight, so a component's own look of the focus wins: a
  new rule there with a class's weight would frame whole fields again.
- Toasts are monochrome cards on the inverse surface; only the icon takes the tone colour (`--ds-color-*-on-inverse`).
- Brand: the mark is the message `К` (English "C") and the short name `КОД` (English "ODC"), on the server too (e-mail
  header, authenticator issuer).
- Popovers (`Select`, `DatePicker`) are `popover="manual"` panels in the top layer, placed next to their control, so
  they also open above modal dialogs.
- **One scrollbar everywhere** (`global.module.css`; the page's own, dialogs, grids, lists): a rounded thumb without arrows or
  a track. An area with round corners adds only a margin of its track (`Dialog`, `DataGrid`). In Chromium do not set
  `scrollbar-width` or `scrollbar-color` (they switch the `::-webkit-scrollbar` styles off) but to hide a scrollbar.
- **Fluid scale** (`global.module.css`): the root font size is `clamp(100%, 75% + 0.3125vw, 125%)` — 16 px up to a
  1280 px viewport, 20 px at 2560 px. Write every size in `rem` (never `px` for layout, type, space or panels) so it
  scales; `px` stays for hairlines, shadows, blur and media-query breakpoints (media queries ignore the root size).
  `--ds-container` is 85rem, 96rem from 1600 px. Wide layouts (`@media (min-width: 1600px)`, Material 3
  "extra-large") add columns or widen side panels (news grid 16rem cards, chat list 20–26rem) instead of only growing.
  Do not use CSS `zoom`, `transform: scale` or `vw`-only font sizes; check new layouts at 1366, 1920 and 2560 px.
- **Folding panels**: `Disclosure` (`shared/ui`: title, optional hint, icon, count; `open` unfolds it when it becomes true,
  e.g. for an error inside) — a sheet that unfolds under a
  perforated line, its knob turning from plus to minus — never a bare `<details>`. It is the native element (keyboard,
  the browser's search in the page) with CSS motion only; another folding shape composes the same motion from
  `shared/styles/unfold.module.css` (the branches of `UnitTree`). Its tones are mixed from its own ink, so it stands on
  inverse surfaces too. In the manual a question of `<Faq>` is `<Question title>`.
- **Less motion**: the rule at the end of `global.module.css` shortens every animation and transition to 0.01 ms under
  `prefers-reduced-motion: reduce` — not to zero, so the events that end a transition or an animation still come —, and the duration tokens, for
  `::backdrop` and `::details-content`, which a universal selector does not reach. `Progress` keeps still
  stripes, `Skeleton` its pause before it shows, `OtpInput` the delay that holds the browser's autofill colour. A script that
  scrolls takes `scrollBehavior()` of `shared/lib/motion.ts`, never `"smooth"`.
- `public/manifest.webmanifest` lets a browser install the cabinet; the only service worker,
  `public/push-worker.js`, shows notifications and opens addresses of the cabinet: nothing works or is kept offline (`ClientFilesTests` of the integration tests hold how it is served). The page keeps a single `theme-color`, which the
  theme and the person's colours rewrite.
- **What an action shows comes into view**: a result, a next step or a missing field that appears above the pressed button
  is brought to the top with `revealTop(element)` or `useReveal(value)` (`shared/lib/reveal.ts`), which move nothing when
  it is already in sight; never a bare `scrollIntoView` for that. `Wizard`, `SigningResult`, `PhotoPicker` and
  `Pagination` (the start of its own list: the element that holds it) do it themselves.
- Steppers: `Wizard` (`shared/ui`) for forms the user moves through freely (Back / Next; with a single step it is a plain form
  without a stepper); `StepProgress` for flows the
  server drives one step at a time (activation). Both share the same look.
- **Sign-in pages fit the screen** (every step from 1366 × 650 and 375 × 667 up, checked by measuring): `AuthLayout`
  sets the vertical rhythm from the screen height within rem bounds (`--auth-space` between blocks, `--auth-space-sm`
  inside forms: `clamp(rem, svh, rem)` with a `vh` line before it as the fallback), caps the photo frame
  (`--photo-frame-size`, read by `PhotoPicker`) by `svh`, makes headings one step smaller under `max-height: 760px`, and
  keeps `min-height: 100svh` so a shorter screen scrolls. Icons stand beside the heading (`AuthHeader`), the QR code
  beside the steps (container query on the card), the chosen photo's drop zone turns compact (`FileDrop compact`).
  A new step or text must keep fitting: measure it at 1366 × 650.

## Tests

Vitest + happy-dom + Testing Library + MSW (`pnpm test`, `pnpm test:coverage` → `coverage/index.html`). A test sits next
to its module (`LoginPage.test.tsx`). Shared helpers live in `src/test` (excluded from coverage and from the lint
rule that keeps features apart):

- `renderPage(element, { path, url, user, routes, state })` (`@/test/render`): renders inside the app's providers —
  a fresh query client (no retries) with the auth context already in the cache (`user` defaults to a user with every
  permission, `null` = visitor), a memory router (`path` is the route pattern, `url` the opened address, `state` the
  history state the list views read), Lingui in Ukrainian, toasts and confirmation dialogs. Returns `user`
  (user-event), `queryClient` and `router`. A navigation to an unrendered route shows its address:
  `await navigatedTo()`.
- `mockApi(method, "/api/v1/documents/{id}", answer)` (`@/test/server`): mocks an endpoint (OpenAPI path) and returns
  the recorded calls (`path`, `query`, `headers`, JSON or form `body`). The answer is a JSON body, a status code, a
  whole response (`problem(status, code, detail)`: the server's problem details, sent for every call) or a function.
  **Every request needs a handler**: an unmocked call fails the test.
- `makeUser`, `makeAuthContext`, `makeUserRef`, `makePage` (`@/test/factories`); type other fixtures with
  `Schemas["DocumentDetailsDto"]` so a contract change breaks the test at compile time.
- `src/test/architecture.test.ts` checks the sources: every `queryFn` passes the abort signal, no hand-written
  `fetch("/api/…")`.
- Query by role and visible Ukrainian text (`getByRole("button", { name: "Зберегти" })`, `getByLabelText`), not by CSS
  classes. Cover the success path, every validation message, every error code the page handles, permission-dependent
  UI (render with `makeUser({ permissions: [...] })`), empty and loading states, and what is sent (body, query, the
  `X-CSRF-TOKEN` header on state-changing calls).
- happy-dom lacks the popover API and modal dialogs; `src/test/setup.ts` adds minimal stand-ins. A confirmation dialog
  is found by its heading (`findByRole("heading", { name })` → `closest("dialog")`); its action button can share the
  name of the close button, take the last one.
- The signing worker: `vi.mock("@/shared/signing/client", …)` with `FakeSigningClient` (`@/test/signing`, see its
  comment): `signing` sets the answers (providers, failures, `verifyResult` / `verifyFailure`), records the calls
  (`signingCommands()`); `resetSigning()` before each test. `client.test.ts` drives the real `SigningClient` against a
  stand-in `Worker` global. A wizard that holds the turn sends a keepalive `DELETE` when it unmounts: answer it before the
  handlers are reset (`SigningWizard.test.tsx`).
- **Long lists are virtualized** (`features/chats/components/MessageList`: `useVirtualizer`, rows of every kind — the top, a day
  separator, a message, the end — as `li`s in flow between two paddings of the `ol`, measured as they are shown). A row is
  measured by its border box, so rows have no margins (spacing is padding: `.day`, `.system`, `.message`); the component
  opts out of the React Compiler (`"use no memo"`, the virtualizer is a mutable object); older messages load when the first
  row comes into the window; the place is kept by the first message in view (`getOffsetForIndex`); the message being edited
  stays in the page (`rangeExtractor`), so the range is not always one run: an `aria-hidden` spacer `li` stands for the
  rows skipped between two drawn ones (`spacersOf`: their distance less the grid's gap on both sides; review R6-Q02);
  each row says its place (`aria-posinset`/`aria-setsize`). The scrolling list is `role="log"` with `aria-live="off"`
  (the virtualizer mounts rows again on every scroll, and a live list read them out as new); a visually hidden polite
  region gets the text of each message of another person that arrives (`announcementText`, the last five kept).
  In tests nothing is laid out: `MessageList.test.tsx` stands in a layout (rows 50 px, a spacer as tall as its style,
  a 400 px window, `scrollTop` that scrolls) — copy its `beforeEach` — and wraps `useVirtualizer` to compare where the
  virtualizer places each row with where the page draws it. Only those comparisons call `measureOnObserve` (a
  `ResizeObserver` that reports each size once: rows mounted during a scroll are measured only through it); every test
  under it scrolls several times slower, beyond the 20 s a test has in the full parallel run.
- Live hub messages: `vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"))`, then
  `emitLive("NotificationReceived", dto, 3)` / `reconnectLive()`.
- `ButtonLink`, `StatCard` and breadcrumbs move a target's query string into the history state (`viewTarget`), so
  their `href` is the bare path.
- A click into a Tiptap editor needs a moment before the keys: ProseMirror (prosemirror-view 1.43+) follows the DOM selection
  only after a 20 ms timer of its focus handler, and `user-event` types in the turn of the click, so the first characters
  were lost (a real browser does not: people type later, and Edge typing through Playwright right after a click lost nothing).
  The `user` of `renderPage` is wrapped by `withEditorFocus` (`src/test/editorUser.ts`: `click`/`type` into an editable
  region wait 30 ms); a test that takes the focus another way waits as long itself. Also, ProseMirror reads the DOM
  selection and happy-dom leaves a range in a node that was removed (a browser moves it out), so the next editor of the
  run found a selection that was not in it and lost every character: `setup.ts` empties the selection after each test.
- happy-dom quirks met so far: a `user.click` into a Tiptap editor may leave an empty paragraph before the typed one;
  pointer moves fire a stray `mouseleave` (a hover-closed picker needs `fireEvent.click`); multipart parsing drops
  empty fields and reads non-ASCII file names as Latin-1 (use ASCII names when asserting `FormData`); `user-event`
  installs its own `navigator.clipboard` on setup, so stub the clipboard after `renderPage`; `Selection.modify` is missing
  (ProseMirror calls it when a click lands in an editor that is not empty: `setup.ts` stands in). Lingui components need
  `renderPage` (or an `I18nProvider`), not a bare `render`. Nothing is laid out: `scrollTop` ignores writes (define
  `scrollHeight`/`clientHeight`/`scrollTop` as plain properties when a test needs them), `scrollIntoView` is a spy away,
  `IntersectionObserver` is missing (`vi.stubGlobal` a class that keeps the callback), and ProseMirror cannot place a
  drop (a paste with `clipboardData.files` works). In Tiptap, typed text does not take the stored marks — select the
  text, then apply them from the toolbar; toggling a block twice nests it instead of undoing it; inline code and code
  blocks drop the other marks. Cache updates and live events re-render asynchronously: `findBy*`/`waitFor`. A plain
  `Error` shows a page's fallback message (`describeError` reads only `ApiError`s).
- One test file per module name: TypeScript drops `X.test.tsx` when `X.test.ts` exists (the lint then fails with
  "not found by the project service").
- `app/router/router.test.tsx` captures the route table the app gives `createBrowserRouter` and runs it in a memory router:
  every lazy page loads, the guards redirect, restricted routes answer 403. A new route needs an entry there.
- MSW matches handlers newest first: register `/api/v1/x/{id}` before fixed paths such as `/api/v1/x/options`.
- Timing under the full parallel run: `findBy*`/`waitFor` wait up to 5 s (`configure` in `setup.ts`), a test up to
  20 s (`vite.config.ts`); the manual's search builds its index from every page, so its tests wait up to 30 s (45 s per test). A
  success toast leaves after 4.5 s: assert it **before** the navigation that follows it, never after.

## End-to-end tests (`e2e/`, Playwright)

The built client (`pnpm build`) on a real ODC.Web with the demo data, in Chromium (`E2E_CHANNEL=msedge` uses the
installed Edge instead of a downloaded browser).

```bash
pnpm build
pnpm e2e:server             # (another terminal) ODC.Web on https://localhost:7181, isolated; Ctrl+C removes its databases
pnpm e2e                    # all specs; pnpm e2e e2e/chats.spec.ts for one; E2E_TRACE=1 keeps a trace of a failure
```

- `scripts/e2e-server.mjs` never touches the developer's data: the database `<master>_e2e` (the master's database
  of the user secrets with `_e2e` added, reached as `ConnectionStrings:Administration` when set — `testConnection` —;
  `ConnectionStrings__Database` as it is on CI), its own JWT key, storage, logs, mail
  pickup folder and demo password under `e2e/.state` (ignored by git), `Seed:AdminEmail=admin@odc.local`, no breached
  password check, the trust list shipped with the release and never downloaded (`Signing:TrustList:RefreshInterval`
  0, its cache folder under `e2e/.state`: a newly published list would wait for approval and make `/health/ready`
  degraded; review R7-X03), and `RateLimits:Account` and `RateLimits:AnonymousAccount` 600 instead of 20 and 120 a minute (every spec signs in from one address,
  so the limit answered 429 to a fast run: review R7-A02; the limit itself is tested by `RateLimitTests` of the
  integration tests). `--fresh` drops only `…_e2e` and its `…_e2e_org_*` databases and roles (psql: `PSQL`, PATH or the
  newest PostgreSQL in Program Files) and `e2e/.state`, and stopping the server (Ctrl+C) removes the same, so no run
  leaves databases behind; `--keep` keeps them for the next start (CI does too). One killed outright cannot: the next
  `--fresh` does it. The launch configuration `odc-e2e` runs it with `--fresh`.
- The server of the tests never asks Telegram for the bot's updates, whatever the user secrets hold (one bot answers one poller, and the developer's own cabinet is it); `E2E_TELEGRAM_TOKEN` with `E2E_TELEGRAM_BOT` name a bot for a run that checks the channel, and `Gateway__*` with `Notifications__Telegram__BotId` and `E2E_TELEGRAM_BOT` a running gateway (`services/gateway`) that holds its token.
- `E2E_INSTANCE=<name>` starts a second server beside the usual one, with the database `…_<name>_e2e` and the state `e2e/.state-<name>` (Playwright: `E2E_STATE_DIR`), so a run that must not mix with the other specs' data touches none of it.
- `e2e/real-key.spec.ts` signs with a person's real key and the providers' real servers (a visitor's file, a PDF inside the file, the statement about the taxpayer number, a document in PAdES, CAdES and ASiC-E, and a person without an account who proves who they are and adds the second signature of a chain). One key serves both signers there, and the library adds no second signature of one key to a CMS file (`CtxIsAlreadySigned`: the worker says so in plain words instead of the library's "damaged data"), so a CAdES chain of two needs two people's keys. It is skipped unless `E2E_KEY_FILE`, `E2E_KEY_PASSWORD` and `E2E_KEY_TAX_NUMBER` name one; none of the three is ever written to a log, a trace or the repository (`fillSecret`), its pictures go to `test-results`, and it runs on an instance of its own, dropped afterwards: its data holds a real person's number and signatures.
- Reading the connection string (the database a `ConnectionStrings__Database` names, the `_e2e` suffix, the psql
  environment of `--fresh`) lives in `scripts/connection-string.mjs`; `scripts/connection-string.test.mjs` runs with
  `pnpm test` (a key such as `Database` once lost its letter s there and CI never started the server).
- The global setup waits for the server and activates `admin@odc.local` through the e-mailed code once per database.
- `e2e/support`: `accounts` (the demo e-mails), `signIn` / `signInPage` (password, authenticator, photo through the
  API: fast), `callApi` (a fresh antiforgery token per call, to prepare data), `nextCode` (TOTP, never a step twice:
  `e2e/.state/accounts/<email>.json` keeps the key and the last step), `codeFromMail`, `squarePng`.
- Every test requests the `problems` fixture: a CSP violation, an uncaught error or a console error fails it
  (`problems.allow(/…/)` for one caused on purpose). `pageAs(email)` opens a second person in a browser context of
  their own.
- Each spec signs in as accounts no other spec uses (codes are single-use per account, specs may run side by side);
  tests create their own data with unique names and never rely on totals.
- Traces are off by default: recording one makes every full page load several times slower.
- Wait for the server before `pnpm e2e` after a `--fresh` start (`/health/live` answers `Healthy`): the start wipes
  `e2e/.state` while the global setup would already write there.
- The specs (~15 min on a quiet machine; a loaded one makes live updates and SignalR pings miss their waits):
  `smoke` (public pages, headers, every route of the administrator, the organizations' addresses), `auth` (sign-in and
  out, a wrong password, ending other sessions, activation of a new account), `documents` (a route sent for signing, the
  signer's list, the download, reading the PDF on the card and in the signing window at 320–1920 px, rejection, a saved route, drafts, filters, a draft without signers), `chats` (one-to-one across
  organizations live, attachments, editing, deleting and hiding, a group), `news` (the Tiptap editor with an image, a
  nested discussion, reactions, sorting, unpublishing, deleting), `requests` (submitted, answered by support, closed),
  `admin` (people: invitation, block, password reset; import; roles; unit types and units; an organization's life;
  the audit log), `experience` (English, the manual and its search, the theme, the person's colours, the skip link, the phone layout),
  `exchange` (an export from the button to the number in the menu and the file), `deals` (a deal room from its creation
  to its closing: a document, a colleague, a guest of another organization, the chat, an offered file accepted, a member who leaves), `accessibility` (axe-core on every
  route without an identifier against WCAG 2.2 A and AA in both themes, and a walk with Tab: the focus moves on and is
  never hidden whole; `A11Y_WIDTHS`, `A11Y_THEMES`, `A11Y_ROUTES` ask for more or less, the report goes to
  `test-results/accessibility`; what a program cannot judge, and the known gaps: `docs/ACCESSIBILITY.md`).
- CI: the `e2e` job (PostgreSQL 19, `pnpm build`, the server in Release, `pnpm e2e`; the report, failure screenshots
  and the server's logs as artifacts).

## Gotchas

- **The Lingui macro runs before the React Compiler** (`vite.config.ts`: the order of the plugins). The other way round —
  as it was until 2026-12-25 — the compiler hoisted a static element inside `<Trans>` and renamed a variable whose name
  another scope of the component uses (`number` → `number_1`), the macro then made a message with another placeholder
  and so another identifier, and the page showed the identifier (`ZXZBAV`) instead of the text, in every language; the
  extractor reads the sources and noticed nothing. `pnpm build` ends with `scripts/check-messages.mjs`, which fails
  when a built script asks for a message the catalog does not have or passes a renamed placeholder: if it ever fails,
  look at the order of the plugins first.
- `react-hooks/purity` flags `Date.now()` even inside async handlers of a component; read the clock through a small
  module-level helper called only from handlers (see `answeredAt` in `ActivationPage`).
- An element whose size is measured (`clientWidth` in `PhotoPicker.place`) must not be hidden with `hidden` /
  `display: none` while it is measured — it reads 0. Hide it with `visibility: hidden` (`data-ready` in `PhotoPicker`).
- **CSS module without a used class is dropped**: importing a `.module.css` only for its side effects emits no CSS —
  use at least one of its classes (`global.root` on the root element keeps the global styles).
- **CSP and Vite**: `script-src 'self'` and `font-src 'self'` forbid `data:` URLs, so `build.assetsInlineLimit` is 0
  (Vite would inline small fonts). `img-src` allows `data:` (the authenticator QR code is an `<img>` with an SVG data
  URL) and `blob:`.
- **Vitest transform cache**: `import.meta.glob` results are cached in `node_modules/.vitest-cache`; after adding a
  file a glob should find (e.g. a manual page) delete that folder if a test still sees the old list.
- Manual pages are `React.lazy` components created at module level (`lib/pages.ts`): `use()` with a promise does
  not settle inside act-based tests, and creating a lazy component during render breaks the lint rule and remounts.
  `HelpTopicPage` reads the page's headings in `useEffect` (not a layout effect: a cached page's child effect runs
  before the parent's ref is attached) and passes a stable state setter down, never a new callback per render
  (that looped).
- **Lookups by a value from outside** (server codes, history state): use `Object.hasOwn(map, key)`, not `map[key]` or
  `key in map` — `constructor` or `toString` would match a member of `Object.prototype`.
- Navigating the browser to the same address with another `#hash` does not reload the page (the client keeps its
  language and state); reload explicitly when a test needs a fresh start.
- Shell edits with backticks (template literals) break in Git Bash heredocs; write scripts with the Write tool.
