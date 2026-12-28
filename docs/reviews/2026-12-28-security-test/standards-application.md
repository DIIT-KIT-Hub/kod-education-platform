# Conformance to application security standards

28 December 2026. This stream ran nothing against the system. It read the repository as it lies in the working tree
(commit `8ca0b9da` with uncommitted changes), the reports of the other streams in `streams/`, and the public texts of the
standards.

## How to read this report

- **Verdict.** *Met*: the code or configuration that does it was found. *Partly*: a part is missing, or it holds only in some
  deployments. *Not met*: absent. *Not applicable*: the thing regulated does not exist here.
- **Basis.** *By reading*: the code was read, nothing was tried. *Live S1* (and so on): the named stream also tried the running
  stack; the detail is in its report. The stack ran commit `578be226`, so a finding "fixed in the working tree" has not been
  tried again on the running stack.
- **Remedy size.** Small: up to about a day of a developer. Medium: several days. Large: weeks, or a change of architecture.
- Requirements are paraphrased. For the wording see the source.
- The cabinet is at the stage of a first working version and runs locally. Where a requirement falls on a deployment that does
  not exist yet, the row says so.
- Decisions of the owner that are not counted as risks: the use of the signing library, keys in hardware or a cloud service
  later, no artificial intelligence functions, no office editor. The system claims nothing about recognition of its signatures abroad.

**The result in short.** Most requirements are met, many with live proof. No item still open in the working tree lets a stranger or an
ordinary user reach data they may not see. The openings that matter most are what an intruder keeps after taking one server
process, a firewall that must be switched on by hand, passwords that lean on the hash alone, and missing documents about keys
and data. The summary table and the ordered list of openings are at the end.

## 1. OWASP ASVS 5.0

Version 5.0.0, released 30 May 2025, read from the tagged source of the project: 345 requirements. The target is Level 2, and
Level 3 is judged too. Four requirements have a stricter clause for Level 3 only (3.4.3, 6.3.3, 13.3.1, 16.3.2); the
verdict is for the Level 2 part and the text says what Level 3 lacks.

| Level | Requirements | Met | Partly | Not met | Not applicable |
| --- | --- | --- | --- | --- | --- |
| Level 1 | 70 | 56 | 8 | 0 | 6 |
| Level 2 | 183 | 123 | 26 | 4 | 30 |
| Level 3 | 92 | 47 | 21 | 12 | 12 |

| Chapter | Requirements | Met | Partly | Not met | Not applicable |
| --- | --- | --- | --- | --- | --- |
| V1 Encoding and sanitization | 30 | 24 | 1 | 0 | 5 |
| V2 Validation and business logic | 13 | 10 | 2 | 1 | 0 |
| V3 Web frontend | 31 | 25 | 2 | 4 | 0 |
| V4 API and web service | 16 | 9 | 3 | 0 | 4 |
| V5 File handling | 13 | 10 | 2 | 1 | 0 |
| V6 Authentication | 47 | 35 | 8 | 0 | 4 |
| V7 Session management | 19 | 17 | 1 | 1 | 0 |
| V8 Authorization | 13 | 6 | 7 | 0 | 0 |
| V9 Self-contained tokens | 7 | 7 | 0 | 0 | 0 |
| V10 OAuth and OIDC | 36 | 13 | 1 | 0 | 22 |
| V11 Cryptography | 24 | 15 | 5 | 4 | 0 |
| V12 Secure communication | 12 | 6 | 3 | 2 | 1 |
| V13 Configuration | 21 | 12 | 8 | 1 | 0 |
| V14 Data protection | 13 | 6 | 5 | 2 | 0 |
| V15 Secure coding and architecture | 21 | 17 | 4 | 0 | 0 |
| V16 Security logging and error handling | 17 | 14 | 3 | 0 | 0 |
| V17 WebRTC | 12 | 0 | 0 | 0 | 12 |

### V1 Encoding and sanitization

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 1.1.1 (L2) | Decode input once, before checking it | Met | by reading | The framework decodes the address and JSON once; every bound value is checked after binding (`RequestContracts.cs:29`, `NulCharacters.cs:17`); S3 double-encoded probes held |
| 1.1.2 (L2) | Escape output last, or let the interpreter do it | Met | by reading | React text nodes, parameterized SQL, `QueryHelpers` for addresses (`SsoAddresses.cs:39`), cells neutralized as they are written (`SpreadsheetText.cs:21`) |
| 1.2.1 (L1) | Encode for the HTTP, HTML or XML context | Met | live S3/S3b | React escapes; the only two raw-HTML places take HTML the server sanitized (S10, `ArticleBody.tsx`, `MessageItem.tsx`); headers are written by the framework |
| 1.2.2 (L1) | Encode values in URLs, allow safe schemes only | Met | live S3/S3b | Allowed schemes http, https, mailto, tel (`RichTextSanitizer.cs:55`); S3 `javascript:` and `data:` links were removed |
| 1.2.3 (L1) | Escape data placed in JavaScript or JSON | Met | by reading | No script is generated from data; JSON is written by `System.Text.Json` (`WebServiceCollectionExtensions.cs:284`) |
| 1.2.4 (L1) | Parameterized database queries | Met | live S3/S3b | LINQ and interpolated `ExecuteSqlAsync`, whose values become parameters (`ChatService.cs:548`); S3 injection probes in search, sorting and paging held |
| 1.2.5 (L1) | No OS command injection | Met | by reading | Programs start without a shell and with an argument list (`PostgresTools.cs:34`, `ProgramRunner.cs:84`) |
| 1.2.6 (L2) | No LDAP injection | Met | by reading | Filters are BER structures and never text (`LdapWire.cs:11`, `LdapQuery.cs`); no live directory was tested |
| 1.2.7 (L2) | No XPath injection | Not applicable | by reading | No XPath expression is built from input; XML is walked by element |
| 1.2.8 (L2) | Safe LaTeX processing | Not applicable | by reading | No LaTeX |
| 1.2.9 (L2) | Escape metacharacters in regular expressions | Met | by reading | No pattern is built from input: only `[GeneratedRegex]` constants exist (search of `src`) |
| 1.2.10 (L3) | CSV and formula neutralization, RFC 4180 quoting | Met | live S3/S3b | `SpreadsheetText.cs:21` covers = + - @, full-width forms, tab and line breaks, also after separators; NUL is refused on input (`NulCharacters.cs:17`). Stricter than asked, except that plain phone numbers stay as they are |
| 1.3.1 (L1) | Sanitize HTML from editors with a known library | Met | live S3/S3b | Allow-lists over HtmlSanitizer (`RichTextSanitizer.cs:44`); S3 battery; for chats also confirmed in a real browser (S3c), news and other places not yet |
| 1.3.2 (L1) | No eval or dynamic code | Met | live S1 | None in the client source; the CSP has no `unsafe-eval` (`SecurityHeadersMiddleware.cs:35`). The PDF worker alone may compile WebAssembly (:62) |
| 1.3.3 (L2) | Sanitize data before a dangerous context | Met | by reading | File names (`Guard.FileName`), search patterns (`SearchPattern`), cells, header values and lengths by contract |
| 1.3.4 (L2) | Sanitize SVG | Not applicable | by reading | SVG is no accepted type and no image is served in it; every shown photo is AVIF made here |
| 1.3.5 (L2) | Sanitize Markdown, CSS and similar | Met | live S3/S3b | Markdown without raw HTML, then the sanitizer (`RichTextSanitizer.cs:44`) |
| 1.3.6 (L2) | SSRF: allow-list of protocol, host, path, port | Met | live S5 | Public addresses only, checked at the connection (`PublicAddresses.cs:69`); https and listed ports; 12 hostile webhook addresses refused live (S3). Detail in section 7 |
| 1.3.7 (L2) | No template injection | Met | by reading | .docx fields are replaced as XML text; no template language is evaluated (`DocxPackage.cs:254`) |
| 1.3.8 (L2) | No JNDI injection | Not applicable | by reading | No Java |
| 1.3.9 (L2) | Sanitize what goes to memcache | Not applicable | by reading | No memcache; Valkey carries only live messages through its client library |
| 1.3.10 (L2) | No hostile format strings | Met | by reading | Texts are literal keys with values as arguments (`LocalizationTests`) |
| 1.3.11 (L2) | No SMTP or IMAP injection | Met | by reading | MimeKit builds the message; addresses are normalized to one ASCII mailbox (`EmailAddress.Normalize`), names lose control characters |
| 1.3.12 (L3) | No catastrophic regular expressions | Met | live S3/S3b | Every generated expression has a time-out (`RichTextSanitizer.cs:235`); the quadratic one S3-02 suspected is now a linear scan (`SpreadsheetText.cs:21`) |
| 1.4.1 (L2) | Memory-safe strings and copies | Met | by reading | Managed code; native parsers (libvips, LibreOffice, Tesseract, clamd, the signing library) are bounded, most in processes of their own |
| 1.4.2 (L2) | No integer overflow | Met | live S3/S3b | 64-bit sums for sizes (`WorkbookGuard.cs:63`), range attributes; S3 paging extremes held |
| 1.4.3 (L2) | Release memory and resources | Met | by reading | Garbage collection and `using`; enforced by analyzers as errors |
| 1.5.1 (L1) | XML parsers without external entities | Met | live S9 | DTDs prohibited (`SignatureValidity.cs:145`, `OfficeTextReader.cs:113`, `PdfMetadata.cs:110`, `XadesDocument.cs:584`, `DocxPackage.cs:254`); entity attacks refused live |
| 1.5.2 (L2) | Safe deserialization | Met | by reading | JSON into fixed types only; no `BinaryFormatter`, `TypeNameHandling` or `XmlSerializer` in `src` |
| 1.5.3 (L3) | Parsers of one format agree | Partly | by reading | Duplicate JSON names refused (`WebServiceCollectionExtensions.cs:284`), links resolved as a browser does, PDF read by twin readers held to common files (`PdfParityTests`). But the malware scanner and the cabinet read an archive differently (S3b, S9-02), and no rule names the URL parsers **Remedy:** small: write down which parser decides per format; read a ZIP's directory here before the scan. |

### V2 Validation and business logic

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 2.1.1 (L1) | Documented input rules | Partly | by reading | The generated contract (`/openapi/v1.json`) holds lengths and types; `docs/API.md` lists addresses; the reasons are spread over guides **Remedy:** small: one page of rules per kind of data (number, code, phone, amount, file). |
| 2.1.2 (L2) | Documented rules for combined data | Partly | by reading | Some are written (routes, deadlines, contracts in `CLAUDE.md`), none as one list **Remedy:** small: the same page, a section on combinations. |
| 2.1.3 (L2) | Documented business limits per user and in total | Met | by reading | `docs/CONFIGURATION.md` (`RateLimits:*`, `Storage:Quotas:*`, `Signing:*`), `docs/SECURITY-DESIGN.md:90` |
| 2.2.1 (L1) | Positive validation of all input | Met | live S3/S3b | Every bound contract is checked (`RequestContracts.cs:29`), enum values must exist, NUL refused |
| 2.2.2 (L1) | Validation at the server | Met | live S3/S3b | The slices and aggregates decide; S3 and S8 called the API past the client |
| 2.2.3 (L2) | Combinations are checked | Met | live S8 | Route rules, deadlines, the contract's comparison, revision of a document |
| 2.3.1 (L1) | Steps in order, none skipped | Met | live S8 | State machines in the aggregates; S2 and S8 tried steps out of order |
| 2.3.2 (L2) | Business limits enforced | Met | live S5 | `CountLimits.cs:23`, `SubmissionLimits.cs:21`, `StorageQuota.cs:22`. The SCIM connections per organization are counted under their own advisory lock (`ScimIssuing.ChangeAsync`; S5-S1 was withdrawn, a race test holds it), an administrator's own limit |
| 2.3.3 (L2) | All or nothing | Met | live S8 | One save per database; what crosses databases goes through the outbox in the same save (ADR 0002) |
| 2.3.4 (L2) | Locks against double use | Met | live S8 | Advisory locks and `xmin`; 40 parallel requests held (S8), the webhook race of S5-01 fixed (`CreateWebhookHandler.cs:55`) |
| 2.3.5 (L3) | Several people approve high-value steps | Met | by reading | Destruction needs three different people and a step-up; routes of signatures; held by `DestructionBoundaryTests` |
| 2.4.1 (L2) | Controls against automation | Met | live S1 | Two layers of limits (`RateLimitOptions.cs:32`, `GeneralRateLimits.cs:17`), quotas, lanes; S1, S2, S5 met them live |
| 2.4.2 (L3) | Realistic human timing | Not met | by reading | Rates are limited, no minimum time between steps is asked **Remedy:** small, and a decision: record that rate limits replace it, since fifty documents may be signed in a row on purpose. |

### V3 Web frontend

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 3.1.1 (L3) | Document the browser features relied on, and behaviour without them | Not met | by reading | No such list was found in `docs/CLIENT.md` or the client's guide **Remedy:** small: a table (HTTPS, HSTS, CSP, `__Host-`, SameSite, Fetch Metadata, WebAuthn, WebCrypto) with the behaviour when absent. |
| 3.2.1 (L1) | Responses are not rendered in a wrong context | Met | live S3/S3b | Files leave as attachments (`ResultHttpExtensions.cs:94`), nosniff (`SecurityHeadersMiddleware.cs:130`), CORP same-origin (:135) |
| 3.2.2 (L1) | Text is shown as text | Met | by reading | React text nodes; two reviewed exceptions (S10) |
| 3.2.3 (L3) | No DOM clobbering | Met | by reading | Module scope and TypeScript; the sanitizer's attribute list holds no `id` or `name` for messages |
| 3.3.1 (L1) | Secure cookies with a prefix | Met | live S1 | Every cookie is `__Host-Http-odc.*` and Secure (`SignInCookies.cs:130`) |
| 3.3.2 (L2) | SameSite by purpose | Met | live S1 | Strict everywhere (`SignInCookies.cs:130`), Lax only for the sign-in at a provider (`SsoCeremonies.cs:114`) |
| 3.3.3 (L2) | `__Host-` for host-only cookies | Met | live S1 | As above; exceeds it with the `Http` part |
| 3.3.4 (L2) | HttpOnly, and the value only by Set-Cookie | Met | live S1 | `SignInCookies.cs:130`; no token appears in a body |
| 3.3.5 (L3) | Name and value at most 4096 bytes | Met | by reading | `TokenCookiesTests` |
| 3.4.1 (L1) | HSTS on every response, a year, subdomains | Partly | live S1 | The application sends it everywhere (`StrictTransportSecurityMiddleware.cs:35`), but the proxy's own 429 and 503 do not carry it (`odc.conf:137`) **Remedy:** small: `add_header Strict-Transport-Security … always` in the three named locations of both proxy configurations. |
| 3.4.2 (L1) | CORS origin fixed or allow-listed | Met | live S1 | No CORS header is ever sent |
| 3.4.3 (L2) | CSP with object-src and base-uri none | Met | live S1 | `SecurityHeadersMiddleware.cs:35`. **The L3 clause (nonces or hashes per response) is not met**: an allow-list of 'self' is used, with no inline script **Remedy:** L3 clause, medium: a nonce would need the static page to be rendered; the gain is small with 'self' and no uploads served as script. |
| 3.4.4 (L2) | nosniff everywhere | Met | live S1 | `SecurityHeadersMiddleware.cs:130`; the proxy's own answers have it (`odc.conf:137`) |
| 3.4.5 (L2) | Referrer policy | Met | live S1 | `SecurityHeadersMiddleware.cs:132`; links to other sites add `noreferrer` (`RichTextSanitizer.cs:228`) |
| 3.4.6 (L2) | frame-ancestors on every response | Partly | live S1 | On every application answer (`SecurityHeadersMiddleware.cs:35`) and the maintenance answers; the proxy's own 429 has no CSP (`odc.conf:137`) **Remedy:** small: with 3.4.1. |
| 3.4.7 (L3) | CSP reports go somewhere | Met | live S1 | `report-uri` and `report-to` (`SecurityHeadersMiddleware.cs:35`), `/csp-reports` |
| 3.4.8 (L3) | COOP on documents | Met | live S1 | `SecurityHeadersMiddleware.cs:134` |
| 3.5.1 (L1) | CSRF token or a non-simple header | Met | live S1 | `AntiforgeryEndpointFilter.cs:36`: a token bound to the identity and a refusal of cross-site changes |
| 3.5.2 (L1) | No reliance on preflight that can be avoided | Met | live S1 | The token header is needed whatever the content type |
| 3.5.3 (L1) | Changes only by unsafe methods | Met | live S6 | Routes are typed by method; the callback of a provider is a GET guarded by `state` |
| 3.5.4 (L2) | Separate applications on separate hosts | Met | by reading | One application; the log dashboard is on the loopback only (`docs/STACK.md`) |
| 3.5.5 (L2) | postMessage checks origin and form | Met | by reading | Only same-origin channels and own workers; messages are validated (`identity.test.ts`) |
| 3.5.6 (L3) | No JSONP | Met | by reading | None |
| 3.5.7 (L3) | No protected data in scripts | Met | by reading | Scripts are static build output; S10 found no secret in them |
| 3.5.8 (L3) | Authenticated resources embed only as intended | Met | live S1 | CORP same-origin (`SecurityHeadersMiddleware.cs:135`) and Strict cookies |
| 3.6.1 (L3) | External assets with SRI | Met | by reading | No asset is external; the signing scripts are additionally checked by SHA-256 before they run (`eusign.worker.js`) |
| 3.7.1 (L2) | No obsolete client technologies | Met | by reading | Standard web platform only |
| 3.7.2 (L2) | Automatic redirects only to allowed hosts | Met | live S1 | Redirects are local; a sign-in at a provider goes to an address an administrator configured (`StartSsoHandler.cs:52`) |
| 3.7.3 (L3) | Notice before leaving for another site | Not met | by reading | External links open in a new tab, written out whole when misleading, without a page in between **Remedy:** small, and a decision: a confirmation dialog on links in chats, news and comments. |
| 3.7.4 (L3) | Domain on the HSTS preload list | Not met | by reading | The directive is off by default (`WebServiceCollectionExtensions.cs:98`) and no domain exists yet; the list's own site no longer recommends it **Remedy:** operator's decision, small; leaving it out is defensible. |
| 3.7.5 (L3) | Behave as documented in a browser without the features | Not met | by reading | Follows from 3.1.1: nothing is documented **Remedy:** small: a check of WebCrypto and secure context at the start with a message. |

### V4 API and web service

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 4.1.1 (L1) | Content-Type matches, with a charset for text | Partly | by reading | API answers and proxy pages are typed; the static pages and scripts are sent by the framework's provider (`SpaHostingExtensions.cs:32`), which adds no charset, and the page says it in `<meta>`. Headers were not looked at for this **Remedy:** small: `; charset=utf-8` for html, js, css and json files. |
| 4.1.2 (L2) | Only pages redirect from HTTP to HTTPS | Partly | by reading | The proxy redirects every address of the site, the API too (`odc.conf:107`) **Remedy:** small: on port 80 answer 403 or 426 for `/api/` and redirect only the rest. |
| 4.1.3 (L2) | Headers of the proxy cannot be forged | Met | live S1 | Overwritten (`odc.conf:195`) and believed only from known proxies (`WebServiceCollectionExtensions.cs:210`) |
| 4.1.4 (L3) | Unused methods blocked | Met | live S1 | 405 for what no route names; TRACE and CONNECT refused live |
| 4.1.5 (L3) | Per-message signatures for sensitive transactions | Partly | by reading | Documents and statements are signed by people; webhooks carry an HMAC with a time (`WebhookClient.cs:121`); device-bound renewals are signed. Requests of API keys and SCIM are plain bearer calls **Remedy:** medium: optional HTTP Message Signatures (RFC 9421) for API keys of integrations that change documents. |
| 4.2.1 (L2) | One reading of message boundaries | Met | live S1 | CL.TE, TE.CL, TE.TE, double lengths all refused by the proxy (S1); a refused large body closes its connection (`SecurityHeadersMiddleware.cs:117`). CL.0 not positively excluded |
| 4.2.2 (L3) | Generated Content-Length is right | Met | by reading | Kestrel and HttpClient frame messages; no header is written by hand |
| 4.2.3 (L3) | No connection headers in HTTP/2 | Met | live S1 | nginx refuses them; the downgrade held in S1 |
| 4.2.4 (L3) | No CR or LF in HTTP/2 headers | Met | live S1 | nginx refuses them; S1 probes held |
| 4.2.5 (L3) | No over-long outgoing addresses or headers | Met | by reading | Cookies stay under 4096 bytes (`TokenCookiesTests`), addresses have maximum lengths (`PushAddress.cs:23`), buffers at the proxy fit them |
| 4.3.1 (L2) | GraphQL cost limits | Not applicable | by reading | No GraphQL |
| 4.3.2 (L2) | GraphQL introspection off | Not applicable | by reading | No GraphQL |
| 4.4.1 (L1) | WebSocket over TLS | Met | live S1 | The live connection exists only behind the TLS proxy; HSTS and `connect-src 'self'` |
| 4.4.2 (L2) | Origin checked at the handshake | Met | live S1 | `HubOriginMiddleware.cs:31`, again in `LiveHub.cs:44` |
| 4.4.3 (L2) | Dedicated tokens if sessions cannot be used | Not applicable | by reading | The ordinary session cookie is used |
| 4.4.4 (L2) | Dedicated tokens come from the HTTPS session | Not applicable | by reading | As 4.4.3 |

### V5 File handling

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 5.1.1 (L2) | Documented types, sizes and handling per upload | Partly | by reading | `docs/SECURITY-DESIGN.md:97` and the threat model describe checks, sizes stand in code (`AttachmentRules.cs:14`) and settings; no table per upload **Remedy:** small: a table of every upload: types, size, unpacked size, scan, what a refusal says. |
| 5.2.1 (L1) | Only sizes that can be processed | Met | live S3/S3b | 1 MB unless an endpoint says more (`WebServiceCollectionExtensions.cs:41`), 25 MB a file and 50 MB a message (`AttachmentRules.cs:14`), lanes and deadlines. The scan of a hostile ZIP took 18 s (S9-02) |
| 5.2.2 (L1) | Extension and content agree | Met | live S3/S3b | `FileSignatures` for every upload; images are encoded again; archives in chats are checked by their first bytes only, not by member |
| 5.2.3 (L2) | Archives: unpacked size and count checked first | Met | live S3/S3b | `WorkbookGuard.cs:39`, `SafeZip.cs:33`, `DocxPackage.cs:22`; a kept chat archive is never unpacked here |
| 5.2.4 (L3) | Quota and number of files per person | Met | by reading | `StorageQuotaOptions.cs:27` by bytes, limits of requests for counts; exhausting a quota was not tried live |
| 5.2.5 (L3) | No archives with symbolic links | Not met | by reading | No code looks at link attributes. Nothing is unpacked to a disk here, so there is no harm on the server; a person downloads the archive as it came **Remedy:** small: refuse entries with a symbolic-link mode when an archive is uploaded. |
| 5.2.6 (L3) | Pixel limit | Met | live S3/S3b | 50 and 25 million pixels (`ImageEncoder.cs:23`, :29); held live |
| 5.3.1 (L1) | Uploads are never executed | Met | by reading | Outside the web root, encrypted, served only through the API (`LocalFileStorage.cs`) |
| 5.3.2 (L1) | Paths from generated names | Met | live S3/S3b | Generated storage keys; the person's name is only a label |
| 5.3.3 (L3) | Paths inside archives ignored | Met | by reading | Entries are read into memory by name and never written (`SafeZip.cs:60`) |
| 5.4.1 (L2) | Submitted file names ignored or validated; name in Content-Disposition | Met | live S3/S3b | `ResultHttpExtensions.cs:94`; `Guard.FileName` |
| 5.4.2 (L2) | Served names encoded | Met | live S3/S3b | The framework writes `filename*` (RFC 6266); marks of text direction are removed (S10-04 fixed) |
| 5.4.3 (L2) | Uploads scanned for malware | Partly | live S3/S3b | Every upload path calls `UploadScan.cs`; off until a scanner is configured (a separate profile of the stack), and two variants of the test file passed (S3b) **Remedy:** small: refuse a production start without a scanner unless a setting says so; write down what a scanner does not find. |

### V6 Authentication

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 6.1.1 (L1) | Documented defence against guessing and malicious lock-out | Met | by reading | `docs/SECURITY-DESIGN.md:88`, `docs/CONFIGURATION.md` (`Authentication:SignIn`, `:Lockout`) |
| 6.1.2 (L2) | Documented list of context words for passwords | Partly | by reading | The words are computed from the person's and organizations' names, and the embedded list is in the source (`CommonPasswords.cs:134`); no document lists what counts **Remedy:** small: a paragraph in `docs/SECURITY-DESIGN.md`. |
| 6.1.3 (L2) | All ways of signing in documented together | Met | by reading | `docs/SECURITY-DESIGN.md`, `docs/threat-model.md` (identity), `docs/DEPLOYMENT.md` (provider, directory) |
| 6.2.1 (L1) | At least 8 characters | Met | live S2/S2b | 12 (`Infrastructure/DependencyInjection.cs:307`) |
| 6.2.2 (L1) | People change their password | Met | by reading | `ChangePasswordPage.tsx:75`; a directory's password is changed in the directory |
| 6.2.3 (L1) | Change needs the old password | Met | live S2/S2b | As above, counted by the lockout |
| 6.2.4 (L1) | Checked against at least 3000 common passwords | Partly | by reading | The breach service holds far more, but while it does not answer only some 1300 embedded words remain (`PwnedPasswordValidator.cs:75`, `docs/threat-model.md`) **Remedy:** small: embed the 3000 or more most common passwords of 12 characters and longer beside the words. |
| 6.2.5 (L1) | No composition rules | Met | by reading | Length and lists only (`Infrastructure/DependencyInjection.cs:307`) |
| 6.2.6 (L1) | Masked field, may be shown | Met | by reading | `PasswordInput.tsx` |
| 6.2.7 (L1) | Paste and managers allowed | Met | by reading | `autoComplete` is set (`LoginPage.tsx:129`), nothing blocks pasting |
| 6.2.8 (L1) | Password verified exactly as received | Partly | by reading | Unicode is normalized to NFC before hashing (`CabinetPasswordHasher.cs:50`); nothing is cut or changed in case. NIST SP 800-63B-4 asks for this very normalization, so the two standards differ here **Remedy:** none: keep it and note the reason. |
| 6.2.9 (L2) | 64 characters or more allowed | Met | by reading | Up to 128 (`docs/SECURITY-DESIGN.md`, `PasswordText.cs`) |
| 6.2.10 (L2) | No periodic change | Met | by reading | None exists |
| 6.2.11 (L2) | Context words refused | Met | live S2/S2b | `CommonPasswords.cs:134` |
| 6.2.12 (L2) | Checked against breached passwords | Partly | by reading | Yes, by k-anonymity (`PwnedPasswordValidator.cs:90`); skipped with a warning when the service does not answer (:75) and never repeated **Remedy:** small: remember that a check was skipped and repeat it at the next right password. |
| 6.3.1 (L1) | Guessing defence implemented as documented | Met | live S2/S2b | `SignInThrottle.cs:47`, `AccountLockout.cs:97`, `KnownDevices.cs:29`; parallel guesses held live |
| 6.3.2 (L1) | No default accounts | Met | live S2/S2b | The first administrator has no password; demo accounts only by a setting refused outside Development |
| 6.3.3 (L2) | Several factors to enter | Met | live S2/S2b | A second factor is mandatory. **The L3 clause (a hardware, phishing-resistant factor) is not met**: passkeys are offered, not required **Remedy:** L3 clause, medium: a setting that asks administrators for a passkey (the residual risk is accepted in the threat model). |
| 6.3.4 (L2) | No undocumented way in, equal strength | Met | live S2/S2b | A provider or a directory replaces the password only and the authenticator stays; S6 found no unguarded address |
| 6.3.5 (L3) | People told of suspicious attempts | Met | by reading | Right password with a wrong code, lock, copied sign-in (`AccountSecurityEmails.cs:112`, `AccountEmails.cs:274`, :124) |
| 6.3.6 (L3) | E-mail is no authentication mechanism | Partly | by reading | Never enough alone, but after an administrator's reset of the authenticator a code sent by e-mail beside the password lets a new one be connected (`AccountSecurityEmails.cs:127`) **Remedy:** medium: let an administrator hand the code over in person instead, as a choice of the organization. |
| 6.3.7 (L3) | People told of changed credentials | Met | by reading | `AccountSecurityEmails.cs:32`, :47, :80, `AccountEmails.cs:150`, :232 |
| 6.3.8 (L3) | Valid users cannot be told apart | Met | live S1 | Same answers and near-equal times live (S1, S2: 3.9 ms median difference) |
| 6.4.1 (L1) | Initial codes random, short-lived, not kept | Met | live S1 | `AccountActivationService.cs:421`; ten minutes, five tries, and the person sets the password |
| 6.4.2 (L1) | No hints or secret questions | Met | by reading | None |
| 6.4.3 (L2) | Password reset keeps the second factor | Met | live S2/S2b | The reset goes through an administrator and the activation; the authenticator is asked for afterwards |
| 6.4.4 (L2) | Lost factor: identity proved as at enrolment | Partly | by reading | An administrator resets it and the mailbox is proved again; how the administrator must recognize the person is written nowhere **Remedy:** small: a rule in the manual and the operator's guide (seen in person or called back at a known number), and a required reason in the reset. |
| 6.4.5 (L3) | Reminders before an authenticator expires | Not applicable | by reading | No authenticator of the cabinet expires |
| 6.4.6 (L3) | Administrators start a reset without choosing the password | Met | live S2/S2b | `AccountEmails.cs:62`; nobody ever sees a password |
| 6.5.1 (L2) | Codes work once | Met | live S2/S2b | `ReplayProtectedAuthenticatorTokenProvider.cs:64`; recovery codes and pending sign-ins too |
| 6.5.2 (L2) | Short look-up secrets hashed and salted | Met | by reading | `RecoveryCodeSet.cs:22`: PBKDF2-SHA512, 16-byte salt |
| 6.5.3 (L2) | Codes and seeds from a CSPRNG | Met | by reading | `RecoveryCode.cs:32`, `AccountActivationService.cs:421` |
| 6.5.4 (L2) | At least 20 bits | Met | by reading | Six digits, 65-bit recovery codes, 60-bit long activation codes |
| 6.5.5 (L2) | Codes live at most 10 minutes, TOTP 30 seconds | Partly | live S2/S2b | E-mailed codes ten minutes; a TOTP of the neighbouring step is taken too (`Totp.cs:17`), so a code works up to some 90 seconds. RFC 6238 allows one step of delay **Remedy:** none, or small: accept only the previous step, which makes it 60 seconds. |
| 6.5.6 (L3) | Every factor can be revoked | Met | live S2/S2b | Authenticator, passkeys, recovery codes, by the owner and by an administrator |
| 6.5.7 (L3) | Biometrics only as a second factor | Met | by reading | Only inside a passkey, together with the device |
| 6.5.8 (L3) | TOTP by the server's clock | Met | by reading | `Totp.cs:73` with the server's `TimeProvider` |
| 6.6.1 (L2) | Phone codes only as a weak alternative | Not applicable | by reading | No phone or SMS |
| 6.6.2 (L2) | Out-of-band codes bound to their request | Met | live S1 | Bound to the browser's cookie or the pending sign-in; another browser cannot use the password step (`ActivationChallenge.cs:214`) |
| 6.6.3 (L2) | Out-of-band codes limited | Met | live S1 | Five tries per code, pauses, then long codes |
| 6.6.4 (L3) | Push bombing prevented | Not applicable | by reading | No push authentication |
| 6.7.1 (L3) | Keys that verify assertions protected from change | Partly | by reading | Passkeys' public keys are rows the application's own role may write; changes through the cabinet are audited, a change in the database is not noticed **Remedy:** medium: a keyed hash over account, credential and key. |
| 6.7.2 (L3) | Challenge of 64 bits or more | Met | live S2/S2b | Made by the framework's WebAuthn options and used once (`PasskeyCeremonies.cs:48`) |
| 6.8.1 (L2) | Identity bound to provider and subject | Met | by reading | The link is provider plus `sub` (`CompleteSsoHandler.cs`, `IdentityProvider.LoginProvider`); not tested live |
| 6.8.2 (L2) | Signatures of assertions always checked | Met | by reading | `SsoTokens.cs:101`, asymmetric algorithms only (:117) |
| 6.8.3 (L2) | SAML assertions used once | Not applicable | by reading | No SAML |
| 6.8.4 (L2) | Strength of the provider's sign-in checked, or a fallback documented | Met | by reading | `acr` and `auth_time` are not asked; the documented fallback treats the provider as one factor and always asks the cabinet's own second one (`docs/JWT-CONFORMANCE.md:188`) |

### V7 Session management

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 7.1.1 (L2) | Time-outs documented and justified | Met | by reading | One hour idle, twelve hours in all, with the source (`docs/SECURITY-DESIGN.md:42`, `docs/JWT-CONFORMANCE.md`) |
| 7.1.2 (L2) | Number of parallel sessions documented | Not met | by reading | No limit exists and no document says so; only live connections are limited (`RateLimitOptions.cs:90`) **Remedy:** small: write the decision down; better a limit (for example 20, the oldest ends) in `RefreshTokenStore`. |
| 7.1.3 (L2) | Federated session rules documented | Met | by reading | `docs/DEPLOYMENT.md` (provider), `docs/SECURITY-DESIGN.md`: the cabinet's session is its own |
| 7.2.1 (L1) | Tokens verified by the backend | Met | live S2/S2b | `JwtTokenService.cs:473` |
| 7.2.2 (L1) | Dynamic tokens, no static secret for sessions | Met | by reading | API keys are for programs only and bounded in time and address |
| 7.2.3 (L1) | Reference tokens unique with 128 bits | Met | by reading | A random family key and HMAC (`RefreshToken.cs:43`, :105) |
| 7.2.4 (L1) | New token at every authentication | Met | live S2/S2b | A new family at each sign-in; the previous one of the browser is replaced |
| 7.3.1 (L2) | Idle time-out | Met | by reading | `SessionLifetimeOptions.cs:19`; only the person's activity counts. Its passing was not waited for live |
| 7.3.2 (L2) | Absolute time-out | Met | by reading | `SessionLifetimeOptions.cs:25` |
| 7.4.1 (L1) | An ended session works no more | Met | live S2/S2b | Changes are refused at once and reads within 5 seconds; the reading of S2B-01 (`/auth/context` answering after the end) was withdrawn: that 200 is the anonymous answer with nobody in it (`scripts/main/standing.mjs`) |
| 7.4.2 (L1) | Sessions end when an account is blocked | Met | live S6 | 401 within 3 seconds live (S6) |
| 7.4.3 (L2) | Offer to end other sessions after a changed factor | Met | live S2/S2b | They always end; exceeds it |
| 7.4.4 (L2) | Visible sign-out | Met | by reading | In the shell of every page |
| 7.4.5 (L2) | Administrators end sessions | Met | live S2/S2b | `RevokeUserSessionsHandler.cs:33`; all at once by a new signing key or a restore, not by a button |
| 7.5.1 (L2) | Full re-authentication before changes of authentication data | Partly | live S2/S2b | The second factor is asked again (`AuthorizationDecorator.cs:35`), the password is not, except for a new password **Remedy:** small, and a decision: ask for both only for a new address and authenticator. |
| 7.5.2 (L2) | People see and end their sessions | Met | live S2/S2b | `GET` and `DELETE /api/v1/profile/sessions`, with the step-up |
| 7.5.3 (L3) | Further confirmation for sensitive operations | Met | live S2/S2b | 40 commands marked `[RequiresStepUp]`; signing needs the person's key |
| 7.6.1 (L2) | Session lifetimes between provider and cabinet as documented | Met | by reading | Independent by design; blocking a person here or by SCIM ends the session. Without either, a person removed at the provider keeps working up to 12 hours |
| 7.6.2 (L2) | A session begins by the person's action | Met | live S2/S2b | The provider's callback only opens the step of the second factor |

### V8 Authorization

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 8.1.1 (L1) | Documented rules of functions and data | Met | by reading | `docs/SECURITY-DESIGN.md:69`, `docs/threat-model.md` (authorization), the permission catalog |
| 8.1.2 (L2) | Documented rules of fields | Partly | by reading | Known field rules (taxpayer numbers, applicants' names, titles for guests) are described one by one **Remedy:** small: a table of protected fields: who reads, who writes, in which state. |
| 8.1.3 (L3) | Documented context attributes used in decisions | Partly | by reading | Known device, client address and network, time since confirmation are described in the sign-in section, not as a list **Remedy:** small: one table, with 8.1.4. |
| 8.1.4 (L3) | Documented use of context in decisions | Partly | by reading | Thresholds are there for the sign-in, none for authorization **Remedy:** small: the same table: attribute, threshold, action. |
| 8.2.1 (L1) | Function-level access | Met | live S6 | Every request names its permission or why not; registration refuses one without. S6: 10 824 cells, no mismatch |
| 8.2.2 (L1) | Object-level access | Met | live S7 | One rule for documents (`DocumentVisibility.cs:42`); S7: 1374 reads across and 690 inside organizations held |
| 8.2.3 (L2) | Field-level access | Met | live S6 | Contracts leave out or mask what the reader may not see; S7-02 (old notifications) fixed |
| 8.2.4 (L3) | Adaptive controls at sign-in and during the session | Partly | by reading | At the sign-in: known devices, networks, pauses. During it: device binding where the browser has it and notices of a copy (`AccountEmails.cs:124`), no reaction to a new network **Remedy:** medium: ask for the second factor again when a session's network and browser both change. |
| 8.3.1 (L1) | Decided at the server | Met | live S6 | `AuthorizationDecorator.cs:35`; the client only hides |
| 8.3.2 (L3) | Changed rights apply at once | Partly | live S6 | Changes are judged from the database at once; reads up to 5 seconds later on another server, permissions of a read up to a minute (`docs/SECURITY-DESIGN.md:69`) **Remedy:** small: send the cache drop as a signal (it exists with a broker) and say in the guide that reads lag without one. |
| 8.3.3 (L3) | Decided by the original person's rights | Partly | by reading | Inside the cabinet every slice sees the person. The processing service gets no person and decides nothing about data; reactions run as the system with what the event carries **Remedy:** none needed for now; revisit when a service of its own reads data. |
| 8.4.1 (L2) | Tenants kept apart | Met | live S7 | A database and a role per organization (`OrganizationMiddleware.cs:33`); held live |
| 8.4.2 (L3) | Administration behind several layers | Partly | live S2/S2b | A second factor, a step-up, sessions of an hour, limits. No assessment of the device and no separate network **Remedy:** medium: passkeys for administrators; an optional list of networks for `/admin` at the proxy. |

### V9 Self-contained tokens

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 9.1.1 (L1) | Signature checked first | Met | live S2/S2b | `JwtTokenService.cs:473`; forged tokens refused (S2, `JwtForgeryTests`) |
| 9.1.2 (L1) | Allow-list of algorithms, never none | Met | live S2/S2b | One algorithm per key (`JwtTokenService.cs:367`) |
| 9.1.3 (L1) | Keys only from configured sources | Met | live S2/S2b | The key whose identifier matches exactly (`JwtTokenService.cs:481`); `jku`, `x5u` and `jwk` are not followed |
| 9.2.1 (L1) | Validity times checked | Met | live S2/S2b | `JwtTokenService.cs:392` |
| 9.2.2 (L2) | Type and purpose checked | Met | live S2/S2b | `typ` per kind (`JwtDefaults.cs:34`, `JwtTokenService.cs:376`) |
| 9.2.3 (L2) | Audience checked | Met | live S2/S2b | `JwtTokenService.cs:473` |
| 9.2.4 (L2) | Different audiences when one key serves several | Met | by reading | The pending sign-in has its own audience (`JwtTokenService.cs:151`) |

### V10 OAuth and OIDC

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 10.1.1 (L2) | Tokens only where needed | Met | live S1 | In HttpOnly cookies, encrypted; a provider's tokens never leave the server |
| 10.1.2 (L2) | Answers only for a flow this browser began | Met | by reading | State, nonce and verifier of 32 random bytes in an encrypted cookie (`SsoCeremonies.cs:103`, :89) |
| 10.2.1 (L2) | CSRF in the code flow | Met | by reading | PKCE S256 (`StartSsoHandler.cs:50`) and `state` |
| 10.2.2 (L2) | Mix-up | Met | by reading | The provider is fixed in the cookie and `iss` is compared (`CompleteSsoHandler.cs:82`) |
| 10.2.3 (L3) | Only needed scopes | Met | by reading | openid, email and profile (`StartSsoHandler.cs`) |
| 10.3.1 (L2) | Audience of access tokens | Met | live S2/S2b | As 9.2.3 |
| 10.3.2 (L2) | Decisions by the token's claims | Met | live S6 | Permissions of the token are narrowed by the organization's database |
| 10.3.3 (L2) | User identified by claims never reassigned | Met | by reading | `sub` is the account's identifier |
| 10.3.4 (L2) | Strength and recency verified | Met | live S2/S2b | The step-up reads the confirmation of the very sign-in (`StepUp.cs`) |
| 10.3.5 (L3) | Sender-constrained access tokens | Partly | live S2/S2b | The renewal is bound to the device where the browser supports it; the five-minute access token itself is not **Remedy:** large, waits for the platform: DPoP needs a header navigations do not send. |
| 10.4.1 (L1) | Exact redirect addresses | Not applicable | by reading | The cabinet issues no tokens to other applications: it is no OAuth authorization server |
| 10.4.2 (L1) | Codes used once | Not applicable | by reading | As 10.4.1 |
| 10.4.3 (L1) | Codes short-lived | Not applicable | by reading | As 10.4.1 |
| 10.4.4 (L1) | Only needed grants | Not applicable | by reading | As 10.4.1 |
| 10.4.5 (L1) | Refresh token replay | Not applicable | by reading | As 10.4.1; the cabinet's own refresh tokens rotate and a reuse revokes the family (`RefreshTokenStore.cs:200`), live in S2 |
| 10.4.6 (L2) | PKCE required | Not applicable | by reading | As 10.4.1 |
| 10.4.7 (L2) | Dynamic registration guarded | Not applicable | by reading | As 10.4.1 |
| 10.4.8 (L2) | Absolute end of refresh tokens | Not applicable | by reading | As 10.4.1; the cabinet's own end after 12 hours |
| 10.4.9 (L2) | People revoke tokens | Not applicable | by reading | As 10.4.1; the cabinet's own list of sessions and API keys does it |
| 10.4.10 (L2) | Confidential clients authenticated | Not applicable | by reading | As 10.4.1 |
| 10.4.11 (L2) | Only needed scopes assigned | Not applicable | by reading | As 10.4.1 |
| 10.4.12 (L3) | Only needed response modes | Not applicable | by reading | As 10.4.1 |
| 10.4.13 (L3) | Code with PAR | Not applicable | by reading | As 10.4.1 |
| 10.4.14 (L3) | Only sender-constrained tokens issued | Not applicable | by reading | As 10.4.1 |
| 10.4.15 (L3) | authorization_details from the backend | Not applicable | by reading | As 10.4.1 |
| 10.4.16 (L3) | Strong client authentication | Not applicable | by reading | As 10.4.1 |
| 10.5.1 (L2) | Nonce compared | Met | by reading | `SsoTokens.cs:269` |
| 10.5.2 (L2) | User by `sub` | Met | by reading | As 6.8.1 |
| 10.5.3 (L2) | Metadata's issuer matches exactly | Met | by reading | `SsoClient.cs:42` |
| 10.5.4 (L2) | Audience is the client | Met | by reading | `SsoTokens.cs:241` |
| 10.5.5 (L2) | Back-channel logout guarded | Not applicable | by reading | Not offered |
| 10.6.1 (L2) | Provider: response types | Not applicable | by reading | The cabinet is no OpenID provider |
| 10.6.2 (L2) | Provider: forced logout | Not applicable | by reading | As 10.6.1 |
| 10.7.1 (L2) | Consent for each request | Not applicable | by reading | As 10.4.1 |
| 10.7.2 (L2) | Consent is clear | Not applicable | by reading | As 10.4.1 |
| 10.7.3 (L2) | Consents can be withdrawn | Not applicable | by reading | As 10.4.1 |

### V11 Cryptography

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 11.1.1 (L2) | Documented key policy and lifecycle | Partly | by reading | Rotation of the token key, file keys, passwords and certificates is described (`docs/DEPLOYMENT.md:23`, `docs/INCIDENT-RESPONSE.md`); no policy names owners, life spans and holders of every key. The Data Protection key ring is shared by three processes by design **Remedy:** medium: one document after SP 800-57: key, purpose, holder, life span, rotation, destruction. |
| 11.1.2 (L2) | Cryptographic inventory | Not met | by reading | The assets table of the threat model names many keys, not algorithms, sizes, certificates or allowed uses **Remedy:** medium: a table generated or held by a test, like the API table. |
| 11.1.3 (L3) | Discovery of all cryptography | Not met | by reading | Banned interfaces and analyzers exist, no discovery **Remedy:** small: a test that lists every use of `System.Security.Cryptography` by file. |
| 11.1.4 (L3) | Migration plan, post-quantum too | Not met | by reading | No document mentions it; the proxy may already negotiate the hybrid key exchange (`odc.conf:118`) **Remedy:** small: a section in the inventory: what waits for standards (tokens, signatures, key wrap). |
| 11.2.1 (L2) | Validated implementations | Met | by reading | .NET over OpenSSL or CNG; own code only composes them (LDAP, web push and TOTP formats) |
| 11.2.2 (L2) | Agility: algorithms and keys replaceable | Met | by reading | Versioned file format, tokens by key, older hashes upgraded (`CabinetPasswordHasher.cs:67`), file keys rotated online |
| 11.2.3 (L2) | 128 bits of security everywhere | Partly | by reading | RSA of 2048 bits, some 112 bits, is accepted for token keys (`JwtKeyFile.cs:17`), device keys (`DeviceKey.cs:34`) and providers **Remedy:** small: ask for 3072 bits for a configured token key; device and provider keys are the others' choice. |
| 11.2.4 (L3) | Constant-time operations | Met | by reading | `CryptographicOperations.FixedTimeEquals` wherever a secret is compared (`RefreshToken.cs:105`, `Totp.cs:134`, `ScimAuthenticationHandler.cs:108`); look-ups by hash go through an index |
| 11.2.5 (L3) | Fail securely, no padding oracle | Met | by reading | Any failure to decrypt is one answer: no cookie, no token (`UnsubscribeTokens.cs:92`) |
| 11.3.1 (L1) | No insecure block modes or PKCS#1 v1.5 padding | Partly | by reading | The cabinet's own code uses GCM and OAEP (`PlatformBackups.cs:330`). But the Data Protection keys are wrapped by the framework's `ProtectKeysWithCertificate` (`Infrastructure/DependencyInjection.cs:399`), which uses RSA with PKCS#1 v1.5 and AES-256-CBC (read in the framework's public source) **Remedy:** medium: an XML encryptor of its own (RSA-OAEP-SHA256 with AES-256-GCM) and a decryptor for the old form. |
| 11.3.2 (L1) | Only approved ciphers and modes | Met | by reading | AES-256-GCM (`EncryptedFile.cs:298`); Data Protection's AES-256-CBC with HMAC-SHA256 |
| 11.3.3 (L2) | Encrypted data authenticated | Met | by reading | GCM with the header as associated data (`EncryptedFile.cs:370`); Data Protection's HMAC. The wrap of 11.3.1 is not authenticated, its content is only the key ring |
| 11.3.4 (L3) | Nonces never repeat | Met | by reading | A key per file and a counter with a mark of the last chunk (`EncryptedFile.cs:231`) |
| 11.3.5 (L3) | Encrypt, then MAC | Met | by reading | Data Protection does; the rest is authenticated encryption |
| 11.4.1 (L1) | Only approved hash functions | Met | by reading | SHA-2; SHA-1 only where a protocol fixes it (`CertificateStatus.cs:185`, `PwnedPasswordValidator.cs:53`, `Totp.cs:42`), never for a signature |
| 11.4.2 (L2) | Passwords by a slow function at current settings | Met | by reading | PBKDF2-HMAC-SHA512, 220 000 rounds (`CabinetPasswordHasher.cs:21`): exactly the figure of the current cheat sheet, with no margin. Section 8 |
| 11.4.3 (L2) | Collision-resistant hashes of 256 bits | Met | by reading | SHA-256 and more; weak ones refused (`SignatureAlgorithms.cs:18`) |
| 11.4.4 (L2) | Keys from passwords by key stretching | Met | by reading | No data key comes from a person's password; the master's role password is an HMAC over a random one, and a PFX or PEM file is stretched by its own format |
| 11.5.1 (L2) | Unguessable values: CSPRNG and 128 bits | Partly | by reading | All are from `RandomNumberGenerator`; keys, tokens and links have 160 to 256 bits (`ApiKeyToken.cs:29`, `VerificationCodes.cs:43`). Below: invitations 125 bits (`InvitationCode.cs:49`), recovery codes 65, typed codes 20 to 60, each limited in tries **Remedy:** small: one more character for the invitation; the typed codes are meant to be typed. |
| 11.5.2 (L3) | Random numbers hold under load | Met | by reading | The system's generator |
| 11.6.1 (L2) | Approved key generation and signatures | Met | by reading | P-256 (`JwtSigningKey.cs:210`), keys made by .NET or OpenSSL |
| 11.6.2 (L3) | Approved key exchange | Met | live S1 | ECDHE in TLS and P-256 in web push |
| 11.7.1 (L3) | Memory encryption | Not met | by reading | Not asked of the machine **Remedy:** operator, medium: a host with memory encryption; note it in the guide. |
| 11.7.2 (L3) | Little data exposed, encrypted again at once | Partly | by reading | Files are read in chunks of 64 KB (`EncryptedFile.cs:32`), keys are wiped in places (`RefreshTokenStore.cs:230`); names, phones and taxpayer numbers lie in plain columns, and extracted texts too **Remedy:** large: encrypt the taxpayer number with a keyed hash for its search; disk encryption meanwhile. |

### V12 Secure communication

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 12.1.1 (L1) | Only TLS 1.2 and 1.3, the newest preferred | Met | live S1 | `odc.conf:122`; live in S1 |
| 12.1.2 (L2) | Recommended suites, forward secrecy | Met | live S1 | Six ECDHE suites with authenticated encryption (`odc.conf:123`). The client's order is kept, since all are strong |
| 12.1.3 (L2) | Client certificates verified before use | Met | live S4 | `PinnedAuthority.cs:67`; wrong names and authorities refused live (S4, S2b) |
| 12.1.4 (L3) | Revocation, such as OCSP stapling | Not met | by reading | No `ssl_stapling` in `odc.conf`; revocation is not asked for the internal authorities, which publish none **Remedy:** small where the site's authority still offers OCSP: two lines and a resolver; otherwise short-lived certificates. |
| 12.1.5 (L3) | Encrypted Client Hello | Not met | by reading | Not configured **Remedy:** operator, waits for a stable nginx and DNS records; the site's name is public. |
| 12.2.1 (L1) | TLS for everything external | Met | live S1 | Port 80 only redirects (`odc.conf:101`) |
| 12.2.2 (L1) | Publicly trusted certificates | Not applicable | by reading | No public deployment exists; the stack has a test authority. The guide asks for a real one |
| 12.3.1 (L2) | Encryption on every connection | Partly | live S4 | Broker, cache, processing, mail, directory and remote PostgreSQL use TLS; the database of the stack is a Unix socket. In clear: the proxy to the web process and to `auth` (`stack/compose.yaml:301`), clamd, on closed networks of one machine **Remedy:** medium: a certificate for the web process and `proxy_ssl_verify`; clamd over a Unix socket. |
| 12.3.2 (L2) | Clients verify server certificates | Met | live S4 | `AuthServerHandler.cs:39`, `LdapTrust.cs:31`; no place turns it off |
| 12.3.3 (L2) | TLS between internal HTTP services | Partly | by reading | The back channel and the processing service have it (`BackChannelListener.cs:216`); the proxy speaks plain HTTP to the application (`odc.conf:205`) **Remedy:** medium: with 12.3.1. |
| 12.3.4 (L2) | Internal certificates from pinned authorities | Met | live S4 | `PinnedAuthority.cs:67`, `RedisBackplane.cs:98` |
| 12.3.5 (L3) | Strong authentication between services | Partly | live S4 | Mutual TLS for `auth` and the processing service; passwords for the database, the broker and the cache; nothing for clamd and none between proxy and web **Remedy:** medium: client certificates for the broker and the cache. |

### V13 Configuration

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 13.1.1 (L2) | Documented communication needs | Met | by reading | `docs/STACK.md` (who reaches whom, ways out), `docs/SERVICES-ANALYSIS.md:289` |
| 13.1.2 (L3) | Documented connection limits and behaviour at them | Met | by reading | The connection budget in `docs/DEPLOYMENT.md`, 503 codes with `Retry-After` |
| 13.1.3 (L3) | Documented resource strategies | Partly | by reading | Time-outs, retries and lanes are described where they belong, and not as one table **Remedy:** small: a table per outside service: time-out, tries, pause, what the person sees. |
| 13.1.4 (L3) | Documented secrets and rotation schedule | Partly | by reading | The token key once a year (`docs/DEPLOYMENT.md:23`); the other secrets have commands and no term **Remedy:** small: a term for each secret in the document of 11.1.1. |
| 13.2.1 (L2) | Service accounts without unchanging passwords | Partly | live S4 | Accounts are individual and least-privileged; the credentials of the database, broker, cache and mail are passwords that change only when an operator changes them **Remedy:** medium: certificates for the database, broker and cache; `rotate-passwords` on a schedule until then. |
| 13.2.2 (L2) | Least privilege between components | Met | live S4 | Owner, administration and application roles apart; tried live in S4 |
| 13.2.3 (L2) | No default credentials | Met | live S4 | Generated by the setup (`stack-setup.sh:66`) |
| 13.2.4 (L2) | Allow-list of outside systems | Partly | live S4 | By purpose: relay, directory, push and ports of webhooks. A webhook may call any public host by design, and the firewall of the containers is applied by hand and was missing on the tested host (S4-F1) **Remedy:** small: a systemd unit for `stack-egress.sh` and a warning when the rules are missing. |
| 13.2.5 (L2) | Server configured with what it may load | Partly | live S4 | As 13.2.4 **Remedy:** small: with 13.2.4. |
| 13.2.6 (L3) | Connections follow their documentation | Met | by reading | `DatabaseOptions`, `RelayLane.cs:26`, redirects and proxies off in every client (`WebhookConnection.cs:37`) |
| 13.3.1 (L2) | Secrets in a managed store, not in code or artefacts | Partly | live S11 | systemd's encrypted credentials or files outside the repository; the stack keeps plain files readable by the host's root. No vault. **The L3 clause (hardware) is not met**, deferred by the owner **Remedy:** medium: a documented way to a secret store for the stack. |
| 13.3.2 (L2) | Least privilege for secrets | Partly | live S4 | The token key only with `auth`, the mail password only with the worker; the key ring and the database accounts are with all three processes (`docs/STACK.md`) **Remedy:** large: the next phases of ADR 0010. |
| 13.3.3 (L3) | Cryptography inside a security module | Not met | by reading | Keys are in the processes' memory; hardware support exists in code for the token key only and is not tried **Remedy:** deferred by the owner; no action now. |
| 13.3.4 (L3) | Secrets expire and rotate as documented | Partly | by reading | API keys and SCIM tokens end by themselves; a token key older than a year is a warning (`JwtKeyMonitor.cs:91`); database and broker passwords do not end **Remedy:** small: warn of the age of every secret like that of the token key. |
| 13.4.1 (L1) | No source control metadata deployed | Met | live S11 | The build context is an allow-list (`.dockerignore`), and only an archive is deployed |
| 13.4.2 (L2) | Debug modes off | Met | live S1 | Settings are refused outside Development (`SettingsValidation.cs:40`); errors are generic live |
| 13.4.3 (L2) | No directory listings | Met | live S1 | None is configured; S1 |
| 13.4.4 (L2) | No TRACE | Met | live S1 | 405 live |
| 13.4.5 (L2) | Documentation and monitoring not exposed | Met | live S1 | OpenAPI only in Development; health only from the loopback (`odc.conf:238`) |
| 13.4.6 (L3) | No detailed versions shown | Met | live S1 | `Server` off (`WebServiceCollectionExtensions.cs:109`), `server_tokens off` for every server (`odc.conf:85`; S1-01 fixed) |
| 13.4.7 (L3) | Only expected file extensions served | Met | live S1 | A fixed provider of types (`SpaHostingExtensions.cs:32`) over the built folder; unknown extensions are 404 |

### V14 Data protection

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 14.1.1 (L2) | Sensitive data classified into levels | Not met | by reading | The assets table (`docs/threat-model.md:24`) says why each matters, without levels **Remedy:** medium: levels (public, internal, personal, secret) and a level for every table and file category. |
| 14.1.2 (L2) | Protection requirements per level | Not met | by reading | Follows from 14.1.1; the measures exist and are described per topic **Remedy:** medium: a matrix of level against encryption, retention, logging, access. |
| 14.2.1 (L1) | Nothing sensitive in addresses | Partly | live S4 | Tokens and taxpayer numbers travel in bodies or headers. In addresses: names and e-mails typed into searches, the unsubscribe token (RFC 8058), the code of a printed copy (masked in every log: `SecretPaths.cs:7`) **Remedy:** medium: searches of people by POST, as already done for the taxpayer number. |
| 14.2.2 (L2) | No sensitive data in server caches | Met | live S1 | The proxy caches nothing; `no-store` on the API (`SecurityHeadersMiddleware.cs:136`) |
| 14.2.3 (L2) | Nothing to untrusted parties | Met | by reading | No trackers and no outside asset; the breach check sends five characters of a hash |
| 14.2.4 (L2) | Controls as documented per level | Partly | by reading | Encryption, masking and retention exist per topic; there are no levels to hold them to **Remedy:** with 14.1.2. |
| 14.2.5 (L3) | Caches hold only expected content; 404 for missing files | Partly | live S1 | Missing files with an extension are 404; an address without one answers the page with 200 (S1: `/.git/config`). It is static and holds no data, so nothing leaks into a cache **Remedy:** small: 404 for paths that begin with a dot and for those no route of the client knows. |
| 14.2.6 (L3) | Only the least sensitive data returned, masked | Met | live S6 | Taxpayer numbers hidden or masked by right; keys shown once |
| 14.2.7 (L3) | Retention by class | Partly | by reading | Automatic for logs, notifications, e-mail, appeals, queues and records of runs; documents by cases. Chats, comments, requests and accounts of people who left have no term **Remedy:** medium: terms per kind and an optional clean-up of chats. |
| 14.2.8 (L3) | Metadata removed from uploaded files | Partly | live S3/S3b | Photos are encoded again without it; HEIC, GIF, video, audio and office files keep theirs (S3b), and nobody is told **Remedy:** small: say so beside the upload; medium: strip it from HEIC and GIF. |
| 14.3.1 (L1) | Data cleared from the client at the end | Met | by reading | `ClearSiteData.cs:18`, and the client forgets by itself (`forgetSignedOut`) |
| 14.3.2 (L2) | No caching in browsers | Met | live S1 | `SecurityHeadersMiddleware.cs:136`; photos are private and checked before each 304 (`ResultHttpExtensions.cs:117`) |
| 14.3.3 (L2) | No sensitive data in browser storage | Met | by reading | Theme, colours, the side menu and the last page only (`lastPage.ts:24`, `theme.ts:29`; S10) |

### V15 Secure coding and architecture

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 15.1.1 (L1) | Documented terms for vulnerable components | Met | by reading | `SECURITY.md:16`: 3, 14 and 90 days |
| 15.1.2 (L2) | SBOM and trusted sources | Met | live S11 | CycloneDX with each release; one package source with mapping |
| 15.1.3 (L2) | Documented heavy functions and their limits | Met | by reading | `docs/CONFIGURATION.md`, `docs/SECURITY-DESIGN.md:90`, `docs/STACK.md` |
| 15.1.4 (L3) | Risky components named | Partly | by reading | The threat model names the signing library, LibreOffice, Tesseract, libvips and pdf.js; no list under that heading **Remedy:** small: a list with the reason and the isolation of each. |
| 15.1.5 (L3) | Dangerous functions named | Partly | by reading | As 15.1.4: parsers of strangers' files, started programs, calls to typed addresses **Remedy:** small: with 15.1.4. |
| 15.2.1 (L1) | No component past its terms | Partly | live S11 | No known vulnerable package; the system packages of the images are not scanned, layers of apt were old, and two affected versions could not be established (S11-03) **Remedy:** small: scan the built images in CI and rebuild them weekly. |
| 15.2.2 (L2) | Defence against exhausting functions | Met | live S3/S3b | Lanes per server and per person (`RelayLane.cs:26`, `FairImageProcessor.cs:17`, `SpreadsheetLane.cs:10`, `PasswordLane.cs:18`) |
| 15.2.3 (L2) | Only what production needs | Partly | live S11 | The image held `appsettings.Development.json` and 18 symbol files (S11) **Remedy:** small: leave both out of the publish. |
| 15.2.4 (L3) | Dependencies from the expected place | Met | live S11 | `nuget.config` clears and maps sources; lock files; `NuGetConfigTests` |
| 15.2.5 (L3) | Extra protection around dangerous parts | Met | live S4 | A processing service without network or data, workers without network for PDFs, read-only containers. Without that service the parsers run in the cabinet's process |
| 15.3.1 (L1) | Only needed fields returned | Met | live S6 | Contracts of their own per answer |
| 15.3.2 (L2) | Redirects not followed | Met | by reading | `WebhookConnection.cs:37`, `DocumentsModule.cs:244`, `IdentityModule.cs:147`, `NotificationsModule.cs:164` |
| 15.3.3 (L2) | No mass assignment | Met | live S6 | A contract per request with only its fields; unknown fields are ignored. Section 7 judges that |
| 15.3.4 (L2) | The client's real address | Met | live S1 | `odc.conf:195`, `WebServiceCollectionExtensions.cs:210`; one hop, known proxies only |
| 15.3.5 (L2) | Strict types | Met | live S3/S3b | C# and TypeScript; numbers never as text (`WebServiceCollectionExtensions.cs:284`) |
| 15.3.6 (L2) | No prototype pollution | Met | by reading | No deep merge of input; maps for dynamic keys; TypeScript throughout. By reading only |
| 15.3.7 (L2) | No parameter pollution | Met | live S3/S3b | Each parameter is bound from one declared source; a repeated single one does not mix sources |
| 15.4.1 (L3) | Shared objects are thread-safe | Met | by reading | Concurrent collections and immutable snapshots (the registry), semaphores for lanes |
| 15.4.2 (L3) | Check and use are one step | Met | live S8 | Reservations by one statement (`AccountLockout.cs:97`), row locks, `xmin`; S5-S1 was withdrawn: that count is under a lock of the organization (`ScimIssuing.ChangeAsync`) |
| 15.4.3 (L3) | Locks consistent, no deadlock | Met | by reading | A fixed order of advisory locks, time limits on waiting, a retry on deadlock |
| 15.4.4 (L3) | Fair share of resources | Met | by reading | A person's share of images and relay turns (`FairImageProcessor.cs:17`, `RelayLane.cs:26`) |

### V16 Security logging and error handling

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 16.1.1 (L2) | Inventory of logs | Partly | by reading | `docs/OBSERVABILITY.md` names the application's logs, formats, places and terms and what is left out; the proxy's error log, PostgreSQL's and the host's have no term or reader named **Remedy:** small: a table with a row per layer. |
| 16.2.1 (L2) | Who, what, when, where | Met | live S4 | A trace identifier, person, organization, address and agent (`LoggingDecorator.cs:70`, `docs/OBSERVABILITY.md`) |
| 16.2.2 (L2) | Synchronized clocks, time zone in entries | Partly | by reading | Entries carry an offset (`LoggingExtensions.cs:36`) and the audit is UTC; no guide asks for time synchronization, though tokens and codes depend on it **Remedy:** small: ask for chrony or systemd-timesyncd in `docs/DEPLOYMENT.md` and warn when the database's clock differs. |
| 16.2.3 (L2) | Logs only where documented | Met | live S4 | File, table, collector, each by a setting |
| 16.2.4 (L2) | Common format, can be correlated | Met | by reading | CLEF and OpenTelemetry (`docs/OBSERVABILITY.md`) |
| 16.2.5 (L2) | Sensitive data masked in logs | Met | live S4 | No text of a request (`LoggingDecorator.cs:87`), codes masked (`SecretPaths.cs:7`), secrets masked in the audit (`AuditChanges.cs:35`); S4 found none |
| 16.3.1 (L2) | All authentication logged with its kind | Met | live S2/S2b | `AuditActions.cs:9` to :121 |
| 16.3.2 (L2) | Refused authorization logged | Met | live S6 | A warning with the code and person (`LoggingDecorator.cs:153`). **The L3 clause (every decision) is met only for changes and the reading of audit logs** **Remedy:** L3 clause, small: audit the opening of chosen personal data, as is done for signed statements. |
| 16.3.3 (L2) | Documented security events and bypass attempts logged | Met | live S2/S2b | `docs/INCIDENT-RESPONSE.md` lists them and `IncidentResponseTests` holds the names |
| 16.3.4 (L2) | Unexpected errors and TLS failures logged | Met | by reading | `ApiExceptionHandler.cs:227`; failures of the broker, cache and `auth` |
| 16.4.1 (L2) | No log injection | Met | live S3/S3b | `SingleLineSink.cs:21`; structured JSON in the stack |
| 16.4.2 (L2) | Logs protected from reading and change | Met | live S4 | Folder of the service account; the audit is append-only with a keyed chain (`AuditArchives.cs:96`, `AuditChain.cs:102`). Plain log files can be changed by the process that writes them |
| 16.4.3 (L2) | Logs sent to a separate system | Partly | live S4 | Possible (collector, OpenSearch) and advised; off by default, and the stack's store is on the same machine **Remedy:** small for the operator: a collector on another machine, required in the production check-list. |
| 16.5.1 (L2) | Generic error messages | Met | live S1 | `ApiExceptionHandler.cs:90`: a trace identifier only |
| 16.5.2 (L2) | Secure when an outside service fails | Met | live S4 | 503 with `Retry-After`; nothing falls back to a weaker way |
| 16.5.3 (L2) | No fail-open | Met | live S8 | Rights that cannot be asked are refused; a scanner that is down refuses uploads. One deliberate exception: the breach check (6.2.12) |
| 16.5.4 (L3) | A last handler for all errors | Met | live S3/S3b | `ApiExceptionHandler.cs:51`; two 500s found by S3b were answered and logged by it, then fixed |

### V17 WebRTC

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| 17.1.1 (L2) | TURN addresses | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.1.2 (L3) | TURN ports | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.1 (L2) | DTLS key | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.2 (L2) | DTLS suites | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.3 (L2) | SRTP authentication | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.4 (L2) | Malformed SRTP | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.5 (L3) | SRTP flood | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.6 (L3) | DTLS race | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.7 (L3) | Recording under flood | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.2.8 (L3) | DTLS fingerprint | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.3.1 (L2) | Signalling flood | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |
| 17.3.2 (L2) | Malformed signalling | Not applicable | by reading | No WebRTC: no call, media server or TURN in the product; the Permissions-Policy closes camera and microphone (`SecurityHeadersMiddleware.cs:133`) |

## 2. OWASP Top 10 and API Security Top 10

A category is *Partly* when an open item of weight belongs to it.

### OWASP Top 10, edition 2025

top10.owasp.org/2025. A category is Partly when any requirement under it is open; the last column names the openings. "Proven live" lists the streams that attacked it.

10 rows: 5 met, 5 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| A01 | Broken access control | Met | live S6, S7 | 10 824 cells of addresses and roles without a mismatch (S6), 2 064 object reads inside and across organizations held (S7), CSRF held (S1). S7-01, S7-02, S7-03 are fixed in the working tree; S3C-01 was live in the deployed build |
| A02 | Security misconfiguration | Partly | live S1, S4, S11 | Headers, methods, debug pages, default accounts held (S1). Open: firewall applied by hand (S4-F1), development settings and symbols in the image, proxy answers without HSTS, no `security.txt` **Remedy:** small each: ASVS 13.2.4, 15.2.3, 3.4.1. |
| A03 | Software supply chain failures | Partly | live S11 | Locked packages, pinned actions and images, attested releases, SBOM, daily advisories. Open: the stack is built from a branch without attestation, system packages are not scanned (S11-03) **Remedy:** small: ASVS 15.2.1. |
| A04 | Cryptographic failures | Partly | live S1, S4 | TLS, storage and tokens are sound (section 8). Open: no pepper, RSA PKCS#1 v1.5 in the wrap of the key ring, plain HTTP behind the proxy, no inventory **Remedy:** medium: ASVS 11.3.1, 12.3.1, 11.1.2. |
| A05 | Injection | Met | live S3/S3b, S5, S9 | SQL, search, formulas, HTML, XML and headers held. Script did not run in a real browser from chats, news, titles, tags or file names (S3c) |
| A06 | Insecure design | Met | live S8 | Threat model, limits, state machines; no finding in S8. Races S5-01 fixed, S5-S1 withdrawn (already locked) |
| A07 | Authentication failures | Partly | live S2/S2b | Throttles, one-time codes, passkeys, rotation, time-outs held live. Open: no end after 100 failures, a small embedded list, passkeys not required of administrators **Remedy:** small to medium: N19, ASVS 6.2.4, 6.3.3. |
| A08 | Software or data integrity failures | Met | live S2/S2b, S9, S11 | Signed releases, checked signing library, no unsafe deserialization, keyed audit chain. S9-01 fixed in the working tree |
| A09 | Security logging and alerting failures | Partly | live S4 | Logging and evidence are strong. Open: alert rules and contacts are left to the operator, logs stay on the same machine by default, no rule on clocks **Remedy:** small: ASVS 16.2.2, 16.4.3, G15. |
| A10 | Mishandling of exceptional conditions | Met | live S3/S3b, S8 | One handler, generic answers, fails closed. Three 500s found (S3-01, S3B-01, S3B-02), all fixed |

### OWASP API Security Top 10, edition 2023

owasp.org/API-Security/editions/2023.

10 rows: 8 met, 2 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| API1 | Broken object level authorization | Met | live S5, S7 | Identifiers of other organizations answer 404 to people, keys, MCP and SCIM |
| API2 | Broken authentication | Met | live S2/S2b, S5 | One 401 for every bad key; keys end with revocation, block and ended sessions |
| API3 | Broken object property level authorization | Met | live S6, S5 | Hidden fields without effect; masked fields; SCIM attributes gave no right |
| API4 | Unrestricted resource consumption | Partly | live S1, S3/S3b, S5 | Limits, quotas, lanes. S5-01 and S5-02 fixed; open: S9-02 (18 s for a 300 KB archive) (S5-S1 withdrawn) **Remedy:** small: read the archive's directory before the scan. |
| API5 | Broken function level authorization | Met | live S5, S6 | 443 addresses closed to keys; the matrix of S6 |
| API6 | Unrestricted access to sensitive business flows | Met | live S8, S5 | A key cannot sign, approve or export; limits on sending and invitations |
| API7 | Server side request forgery | Met | live S3/S3b, S5 | Hostile addresses refused when typed; the check at the connection read only |
| API8 | Security misconfiguration | Partly | live S1 | As A02 **Remedy:** small: as A02. |
| API9 | Improper inventory management | Met | live S5 | A generated table of addresses held by a test, one version. Two addresses on the key surface open to no key (S5, observation 1) |
| API10 | Unsafe consumption of APIs | Met | by reading | Time limits, sizes, no redirects, strict readers; providers' answers read only |

## 3. OWASP Web Security Testing Guide: what was tested

The latest tagged release is 4.2; version 5.0 is in development. The numbering below is that of the development branch's
checklist, read on the day of this report, since 4.2 lacks many of today's subjects. 133 rows: 86 live, 4 partly live, 24 by reading only, 2 not tested, 17 not applicable.

The table shows coverage and not success: "live" means that a stream sent real requests for the subject, not that every case of
the guide was run. S3c, the pass in a real browser, finished after the first version of this table; its rows were
brought up to date from its report.

| Category | Test | Coverage | Where, or why not |
| --- | --- | --- | --- |
| INFO | 01 search engines | not applicable | Not public yet |
| INFO | 02 server fingerprint | live | S1-01, fixed |
| INFO | 03 metafiles | live | S1; no robots.txt or security.txt |
| INFO | 04 applications on the server | live | S1, S4 networks |
| INFO | 05 page content | live | S1, S10: no secrets, no source maps |
| INFO | 06 entry points | live | S6 lists 480 addresses |
| INFO | 07 execution paths | by reading only | S6, S8 |
| INFO | 08 framework | live | S1 |
| INFO | 09 architecture | by reading only | S4, documentation |
| CONF | 01 network | live | S4 |
| CONF | 02 platform | live | S4, S11 |
| CONF | 03 old and backup files | live | S1 |
| CONF | 04 administration interfaces | live | S1, S6 |
| CONF | 05 HTTP methods | live | S1, S6 |
| CONF | 06 HSTS | live | S1; port 80 not reached |
| CONF | 07 file permissions | live | S4 (F2) |
| CONF | 08 subdomain takeover | not applicable | No public domain |
| CONF | 09 cloud storage | not tested | S3 storage not configured |
| CONF | 10 CSP | live | S1, S3c in a real browser |
| CONF | 11 path confusion | live | S1 |
| CONF | 12 other headers | live | S1 |
| CONF | 13 feature flags | by reading only | S11 settings |
| CONF | 14 cache poisoning | live | S1: no cache at the proxy |
| IDNT | 01 roles | live | S6 |
| IDNT | 02 registration | not applicable | No self-registration |
| IDNT | 03 provisioning | live | S5 SCIM, S6 |
| IDNT | 04 enumeration | live | S1, S2, S2b |
| IDNT | 05 e-mail verification | live | S1 activation |
| ATHN | 01 default credentials | live | S1, S11 |
| ATHN | 02 lock-out | live | S2, S2b |
| ATHN | 03 bypass | live | S1, S2, S6 |
| ATHN | 04 remembered password | not applicable | No such function; the known device is S2b |
| ATHN | 05 browser cache | live | Headers in S1; the back button and the page cache after a sign-out in a real browser (S3c, item 6) |
| ATHN | 06 weak methods | live | S2 |
| ATHN | 07 security questions | not applicable | None |
| ATHN | 08 change and reset | live | S2, S2b |
| ATHN | 09 alternative channel | partly live | API keys, SCIM, MCP in S5; Telegram and push off |
| ATHN | 10 second factor | live | S2b |
| ATHN | 11 SAML | not applicable | None |
| ATHN | 12 passkeys | live | S2b, software device |
| ATHN | 13 OpenID client | by reading only | S2; no provider signed in through |
| ATHZ | 01 path traversal | live | S1, S3 |
| ATHZ | 02 bypass | live | S6 |
| ATHZ | 03 privilege escalation | live | S6 |
| ATHZ | 04 object references | live | S7 |
| ATHZ | 05 OAuth | by reading only | As ATHN-13 |
| ATHZ | 06 tenant isolation | live | S7, S5 |
| SESS | 01 schema | live | S1, S2 |
| SESS | 02 cookies | live | S1; the cookie of a provider's sign-in read |
| SESS | 03 fixation | live | S2 |
| SESS | 04 exposed variables | live | S1, S10 |
| SESS | 05 CSRF | live | S1, S3c (S3C-01) |
| SESS | 06 sign-out | live | S2 |
| SESS | 07 time-out | by reading only | Hours were not waited for |
| SESS | 08 puzzling | live | S2: pending sign-in |
| SESS | 09 hijacking | live | S2, S2b |
| SESS | 10 JWT | live | S2 |
| SESS | 11 concurrent sessions | live | S2, S2b |
| INJT | 01 SQL | live | S3 |
| INJT | 02 NoSQL | not applicable | None |
| INJT | 03 LDAP | by reading only | No directory started |
| INJT | 04 XPath | not applicable | None |
| INJT | 05 code | by reading only | S3 |
| INJT | 06 command | by reading only | S3b |
| INJT | 07 template | live | S3b .docx templates |
| INJT | 08 SSI | not applicable | None |
| INJT | 09 format string | by reading only | Code |
| INJT | 10 XML | live | S3b, S9 |
| INJT | 11 JSON differentials | live | S3, S6 |
| INJT | 12 CSV | live | S3 |
| INJT | 13 deserialization | by reading only | Code |
| INJT | 14 server-side rendering | partly live | S3b conversion; no network from the converter tried in S4 |
| INJT | 15 prototype pollution | by reading only | Code |
| INJT | 16 mass assignment | live | S6 |
| INJT | 17 Unicode | live | S3 |
| INJT | 18 parameter pollution | live | S3 |
| INJT | 19 response splitting | live | S1, S3 |
| INJT | 20 smuggling | live | S1; CL.0 not excluded |
| INJT | 21 Host header | live | S1 |
| INJT | 22 SMTP | by reading only | Code |
| INJT | 23 SSRF | partly live | Addresses in S3, S5; the connection read only |
| INJT | 24 server redirect | live | S1 |
| INJT | 25 ReDoS | partly live | S3-02 read, not timed |
| ERRH | 01 error handling | live | S1, S3, S3b |
| CRYP | 01 TLS | live | S1, S4 |
| CRYP | 02 padding oracle | by reading only | Code |
| CRYP | 03 clear channels | live | S4 |
| CRYP | 04 weak primitives | by reading only | S2, this report |
| BUSL | 01 data validation | live | S8, S3 |
| BUSL | 02 forged requests | live | S8 |
| BUSL | 03 integrity | live | S8, S9 |
| BUSL | 04 timing | live | S8 races |
| BUSL | 05 use limits | live | S5, S8 |
| BUSL | 06 workflow | live | S8; many blocks only read |
| BUSL | 07 defence against misuse | live | S2 throttles |
| BUSL | 08 unexpected types | live | S3b |
| BUSL | 09 malicious files | live | S3b, S9 |
| BUSL | 10 payment | not applicable | None |
| BUSL | 11 denial of inventory | not applicable | None |
| CLNT | 01 script injection | live | Chats, the news body, titles, tags, names and file names held in a real browser (S3c, items 2–3) |
| CLNT | 02 JavaScript execution | by reading only | S10 |
| CLNT | 03 HTML injection | live | As CLNT-01 |
| CLNT | 04 redirect | live | S1; S10 read |
| CLNT | 05 CSS injection | live | Sanitizer in S3; a stored style cannot draw an overlay in a real browser (S3c, items 3 and 8) |
| CLNT | 06 resource manipulation | by reading only | S10 |
| CLNT | 07 CORS | live | S1 |
| CLNT | 08 clickjacking | live | Headers in S1; framed from another origin the document was opaque (S3c, item 8) |
| CLNT | 09 WebSockets | live | S1 |
| CLNT | 10 messaging | by reading only | S10 |
| CLNT | 11 browser storage | by reading only | S10 |
| CLNT | 12 script inclusion | live | S1 |
| CLNT | 13 tabnabbing | live | S3c: links and `window.opener` |
| CLNT | 14 client templates | not applicable | No template engine |
| CLNT | 15 DOM clobbering | by reading only | S10 |
| CLNT | 16 cross-site leaks | by reading only | Headers only |
| CLNT | 17 client path traversal | by reading only | S10 |
| CLNT | 18 service workers | live | S10; none registered, the workers' own policies read live (S3c, item 6) |
| CLNT | 19 DNS rebinding | by reading only | `AllowedHosts`; unknown names refused by the proxy in S1 |
| CLNT | 20 server-sent events | not applicable | None |
| APIT | 01 reconnaissance | live | S1, S6 |
| APIT | 02 object level | live | S7 |
| APIT | 03 excessive data | live | S6, S7 |
| APIT | 04 function level | live | S6 |
| APIT | 05 authentication | live | S5 |
| APIT | 06 rate limits | live | S1, S5 |
| APIT | 07 mass assignment | live | S6 |
| APIT | 08 GraphQL | not applicable | None |
| APIT | 09 inbound webhooks | not applicable | The cabinet sends webhooks and receives none |
| APIT | 10 gRPC | not applicable | None |
| APIT | 11 consumed services | not tested | No provider or receiver ran |
| APIT | 12 SOAP | not applicable | None |
| APIT | 13 JSON-RPC and MCP | live | S5 |
| WASM | 01–06 WebAssembly | by reading only | Only the PDF viewer's own modules and the signing library; read, not attacked |

## 4 and 5. Identity, tokens and protocols

### NIST SP 800-63B-4, authentication and session management

Source: pages.nist.gov/800-63-4, page stamp 26 August 2025. The target is AAL2. The cabinet is no United States federal system, so its own claims (FIPS 140, records rules) are marked not applicable. Section numbers are those of revision 4.

37 rows: 30 met, 3 partly, 3 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| N1 | §2.2.1: a multi-factor authenticator, or a password and a second one | Met | live S2/S2b | Password with TOTP, or a passkey that verified the person (`PasskeySettings.cs:32`) |
| N2 | §2.2.2: authenticated protected channel | Met | live S1 | TLS 1.2 and 1.3 only (`odc.conf:122`) |
| N3 | §2.2.2: at least one phishing-resistant option is offered | Met | live S2/S2b | Passkeys, for every account |
| N4 | §2.2.2: replay resistance | Met | live S2/S2b | TOTP steps, challenges and pending sign-ins are used once (`ReplayProtectedAuthenticatorTokenProvider.cs:64`) |
| N5 | §2.2.2: validated cryptographic modules | Not applicable | by reading | A duty of federal agencies; the cabinet claims no FIPS 140 validation |
| N6 | §2.2.3: re-authentication within 24 hours at most, 1 hour idle | Met | by reading | 12 hours and 1 hour (`SessionLifetimeOptions.cs:19`, :25); outside Development the start refuses longer ones. Stricter than asked |
| N7 | §3.1.1.2: 8 characters with a second factor, 64 or more allowed | Met | live S2/S2b | 12 to 128 (`Infrastructure/DependencyInjection.cs:307`) |
| N8 | §3.1.1.2: no composition rules, no periodic change | Met | by reading | Neither exists |
| N9 | §3.1.1.2: Unicode accepted and normalized | Met | by reading | NFC (`CabinetPasswordHasher.cs:50`) |
| N10 | §3.1.1.2: compared with a blocklist, with the reason told | Partly | by reading | Breach service, embedded words, context words; the breach part is skipped while the service is down (`PwnedPasswordValidator.cs:75`) **Remedy:** small: repeat a skipped check at the next right password; a larger embedded list. |
| N11 | §3.1.1.2: salted, slow hash | Met | by reading | PBKDF2-HMAC-SHA512, 220 000 (`CabinetPasswordHasher.cs:21`) |
| N12 | §3.1.1.2: a further keyed hash with a key kept apart (should) | Not met | by reading | No such key was found; a stolen copy of the master is open to guessing offline, slowed only by the hash **Remedy:** medium: HMAC-SHA256 of the hash with a key outside the database, with a version for its rotation. |
| N13 | §3.1.1.2: no hints, no questions; the whole password checked | Met | by reading | None; nothing is cut |
| N14 | §3.1.1.2: password managers, pasting, showing the password | Met | by reading | `PasswordInput.tsx`, `LoginPage.tsx:129` |
| N15 | §3.1.2: recovery codes used once, hashed, salted, limited in tries | Met | live S2/S2b | `RecoveryCodeSet.cs:22`; ten codes of 65 bits |
| N16 | §3.1.3: e-mail is not an out-of-band authenticator | Met | by reading | E-mail alone opens nothing. The code after an administrator's reset is a step of recovery (section 4.2 allows an issued code by e-mail), not a second factor of a sign-in |
| N17 | §3.1.4: OTP secrets protected, codes accepted once and within their time | Met | live S2/S2b | Encrypted (`UserTokenProtector.cs:11`), one step of drift (`Totp.cs:17`) |
| N18 | §3.2.2: guesses limited | Met | live S2/S2b | Reserved before they are checked, doubling pauses (`AccountLockout.cs:97`) |
| N19 | §3.2.2: at most 100 failures in a row, then the authenticator is disabled | Not met | by reading | The locks grow up to a day, and nothing ends after 100 failures. The threat model accepts it, since a stranger who knows the password could disable the owner's factor **Remedy:** medium: after 100 failures in a row refuse the authenticator (a passkey and an administrator still work) and tell the owner. |
| N20 | §3.2.5: verifier-name binding of the phishing-resistant option | Met | live S2/S2b | WebAuthn origin and RP identifier; a wrong origin refused live |
| N21 | §5.3: sessions watched for signs of a copy | Met | live S2/S2b | Copied sessions, known devices (`RefreshTokenStore.cs:200`, `KnownDevices.cs:29`) |
| N22 | §4.1.2: several authenticators may be bound; people encouraged to have two | Met | live S2/S2b | TOTP, ten passkeys, recovery codes |
| N23 | §4.1.2: a new authenticator is told to the owner | Met | by reading | `AccountSecurityEmails.cs:47`, `AccountEmails.cs:150` |
| N24 | §4.2: saved recovery codes of 64 bits or more; a used one is replaced by a new one | Partly | by reading | 65 bits (`RecoveryCode.cs:32`); a used code is gone, the owner is told how many are left (`AccountSecurityEmails.cs:94`), no new one is made by itself **Remedy:** small: ask for a new set when two are left. |
| N25 | §4.2: issued codes of 6 digits, 24 hours at most by e-mail | Met | live S1 | Six digits, ten minutes, five tries |
| N26 | §4.2: recovery is told to the owner | Met | by reading | `AccountEmails.cs:62`, :99 |
| N27 | §4.5: invalidation at once when an account ends or a factor is lost | Met | live S6 | A block ends every session within 3 seconds live |
| N28 | §4.6: at least two notification addresses supported, every one told | Not met | by reading | One address per account; push and Telegram carry other notices, not those of security **Remedy:** medium: a second address for security notices, or send them to connected channels too. |
| N29 | §4.6: a notice says how to repudiate the event, with contact details | Partly | by reading | The letters say to turn to the administrator at once (`AccountSecurityEmails.cs:24`), and name no address or phone **Remedy:** small: a setting with the contact of support, printed in every security letter. |
| N30 | §5.1: session secrets of 64 bits or more from an approved generator | Met | by reading | 256 bits (`RefreshToken.cs:43`) |
| N31 | §5.1: ended at the sign-out, erased in the browser | Met | live S2/S2b | `ClearSiteData.cs:18`, the family deleted |
| N32 | §5.1: not kept where scripts read them | Met | live S1 | HttpOnly cookies; browser storage has none |
| N33 | §5.1.1: cookies Secure, HttpOnly, host-only, narrow path, SameSite | Met | live S1 | `SignInCookies.cs:130` |
| N34 | §5.1.1: opaque, no personal data in clear, the browser's expiry not relied on | Met | by reading | Contents encrypted (`TokenCookies.cs:33`); every time limit is checked at the server |
| N35 | §5.1.2: an access token is no proof that the person is there | Met | by reading | The idle end follows the person's activity, not renewals (`RefreshTokenStore.cs:627`) |
| N36 | §5.2: re-authentication asks for a factor again | Met | live S2/S2b | A new full sign-in after the end; the step-up in between (`AuthorizationDecorator.cs:35`) |
| N37 | §5.3: that monitoring respects privacy | Met | by reading | Address and agent only, told in the guide; no location look-up |

### RFC 9700, OAuth 2.0 security (January 2025)

The cabinet is a client of outside identity providers and issues its own session tokens to its own page. It is no authorization server for others, so those duties do not apply. The cabinet's session is judged by analogy where the text says "refresh token". Sections 4.15 to 4.18 were not read again for this report.

18 rows: 15 met, 2 partly, 0 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| O1 | §2.1, §4.7: CSRF protection of the callback | Met | by reading | State and PKCE (`SsoCeremonies.cs:89`, `StartSsoHandler.cs:50`) |
| O2 | §2.1.1: PKCE S256, made for each request | Met | by reading | `StartSsoHandler.cs:50` |
| O3 | §4.7.1: PKCE may replace `state` only where the server supports it | Met | by reading | Both are always used, so nothing depends on it |
| O4 | §2.1, §4.4: mix-up defence | Met | by reading | `CompleteSsoHandler.cs:82`, the provider in the encrypted cookie |
| O5 | §2.1.2: no implicit grant | Met | by reading | Code flow only |
| O6 | §2.4: no password grant | Met | by reading | None. The directory sign-in is LDAP, by the organization's choice |
| O7 | §2.6: metadata used | Met | by reading | Discovery with the issuer compared (`SsoClient.cs:42`) |
| O8 | §4.2.4: code and state used once | Met | by reading | The ceremony is redeemed once (`SsoCeremonies.cs:89`) |
| O9 | §4.3.2: no access tokens in addresses | Met | by reading | None |
| O10 | §4.5.3: nonce checked before the token is used | Met | by reading | `SsoTokens.cs:101`, :269 |
| O11 | §4.11: no open redirector | Met | live S1 | Only local addresses (`SsoAddresses.cs:39`) |
| O12 | §4.12: no 307 after a form with credentials | Met | by reading | The callback answers a plain redirect; sign-in posts answer data |
| O13 | §2.2.1: access tokens bound to their sender (should) | Partly | live S2/S2b | As ASVS 10.3.5 **Remedy:** large, waits for the platform. |
| O14 | §2.2.2, §4.14: rotation with detection of reuse | Met | live S2/S2b | `RefreshTokenStore.cs:200`; a returned token within 10 seconds is served the current one, a documented deviation |
| O15 | §4.14.2: refresh tokens end when idle and at security events | Met | live S2/S2b | `SessionLifetimeOptions.cs:19`, the security stamp |
| O16 | §2.3: tokens of least privilege and one audience | Met | by reading | One audience; API keys carry scopes |
| O17 | §4.13: the proxy cleans headers, the way to it is protected | Partly | live S1 | Headers overwritten (`odc.conf:195`); that way is plain HTTP on a closed network **Remedy:** medium: as ASVS 12.3.1. |
| O18 | §2.1, §2.5, §4.1, §4.8 and others: duties of an authorization server | Not applicable | by reading | None for third parties |

### RFC 8725 and its successor draft-10, RFC 7519, RFC 7515

RFC 8725 (February 2020); draft-ietf-oauth-rfc8725bis-10 (21 August 2026, in the editor's queue). `docs/JWT-CONFORMANCE.md` goes through these texts requirement by requirement; its statements were compared with the code and stand.

18 rows: 15 met, 0 partly, 1 not met, 2 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| J1 | 8725 §3.1: algorithm fixed by the verifier, one per key | Met | live S2/S2b | `JwtTokenService.cs:367` |
| J2 | §3.2: suitable algorithms | Met | live S2/S2b | ES256, or RS256 with a configured RSA key; `none` refused live |
| J3 | §3.2: deterministic ECDSA (should) | Not met | by reading | The platform's ECDSA is used; the strength rests on the system's generator **Remedy:** none while the platform offers no switch. |
| J4 | §3.3: every cryptographic operation checked | Met | live S2/S2b | `JwtTokenService.cs:473` |
| J5 | §3.4: input to key agreement and curves checked | Met | live S2/S2b | Device keys must lie on P-256 (`DeviceKey.cs:136`) |
| J6 | §3.5: keys with enough entropy | Met | by reading | Made by a generator (`JwtSigningKey.cs:210`) |
| J7 | §3.6: no compression before encryption | Not applicable | by reading | No JWE |
| J8 | §3.7: UTF-8 | Met | by reading | `System.Text.Json` |
| J9 | §3.8: issuer and subject checked | Met | live S2/S2b | `JwtTokenService.cs:473`, the account's state in the database |
| J10 | §3.9: audience | Met | live S2/S2b | `JwtTokenService.cs:151` |
| J11 | §3.10: `kid`, `jku`, `x5u` not trusted | Met | live S2/S2b | `JwtTokenService.cs:481` |
| J12 | §3.11: explicit types | Met | live S2/S2b | `JwtDefaults.cs:34` |
| J13 | §3.12: rules for kinds of tokens exclude each other | Met | live S2/S2b | Types and audiences differ |
| J14 | bis §3.13, §3.15: limits of PBES2 and decompression | Not applicable | by reading | No JWE |
| J15 | bis §3.14: compact form checked before parsing | Met | live S2/S2b | `JwtCompactForm.cs:14` |
| J16 | 7519 §4, §7.2: registered claims, validation steps | Met | by reading | `JwtTokenService.cs:312`, :392 |
| J17 | 7515 §4.1.11, §5.2, §10.12: `crit` refused, names once, strict base64url | Met | live S2/S2b | `JwtCompactForm.cs:14` |
| J18 | 7515 §10.1, 7517: key entropy, thumbprint as identifier | Met | by reading | `docs/JWT-CONFORMANCE.md` |

### Cookies: rfc6265bis draft-22 and the layered-cookies draft

draft-ietf-httpbis-rfc6265bis-22 (1 December 2025, in the editor's queue); draft-ietf-httpbis-layered-cookies-02 (21 May 2026, expired), which describes the `__Host-Http-` prefix.

6 rows: 6 met, 0 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| K1 | `__Host-`: Secure, path `/`, no Domain | Met | live S1 | All cookies |
| K2 | `__Host-Http-`: also HttpOnly and set by a header | Met | live S1 | All cookies; a browser that does not know it applies `__Host-` |
| K3 | SameSite set, Strict where possible | Met | live S1 | One Lax cookie (`SsoCeremonies.cs:114`) |
| K4 | Name and value at most 4096 bytes, attributes 1024 | Met | by reading | `TokenCookiesTests` |
| K5 | Life of 400 days at most | Met | by reading | The longest is 180 days (`KnownDevices.cs:80`) |
| K6 | Contents not readable where they are sensitive | Met | by reading | `TokenCookies.cs:33` |

### WebAuthn Level 3, duties of the relying party (§7.1, §7.2)

W3C Recommendation, 25 August 2026. The checks are the framework's; what the cabinet sets is cited. Live: S2b drove a software authenticator.

15 rows: 14 met, 0 partly, 0 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| W1 | Type of the client data (create, get) | Met | live S2/S2b | Framework |
| W2 | Challenge random, bound and used once | Met | live S2/S2b | `PasskeyCeremonies.cs:48` |
| W3 | Origin exact | Met | live S2/S2b | `PasskeySettings.cs:35` |
| W4 | Cross-origin use refused | Met | by reading | `PasskeySettings.cs:36` |
| W5 | Hash of the RP identifier | Met | live S2/S2b | `PasskeySettings.cs:30` |
| W6 | Person present and verified | Met | live S2/S2b | `PasskeySettings.cs:32` |
| W7 | Backup flags consistent and stored | Met | by reading | Framework; `Passkey.cs:143` keeps the state. A backed-up flag without eligibility was not sent live |
| W8 | Algorithm one of those offered | Met | by reading | Framework |
| W9 | Attestation: `none` accepted by policy | Met | by reading | `PasskeySettings.cs:34`; the kind of device is not judged |
| W10 | Credential registered to nobody else, identifier of 1023 bytes at most | Met | live S2/S2b | A repeated registration refused live; the length was not tried |
| W11 | Credential belongs to the account; the user handle agrees | Met | live S2/S2b | Another account's step-up and sign-in refused live |
| W12 | Signature | Met | live S2/S2b | Refused live when changed |
| W13 | Signature counter | Met | live S2/S2b | `Passkey.cs:143`: a counter that does not grow is refused |
| W14 | Record updated only after every check | Met | by reading | `SignInFlow.cs:354` |
| W15 | Related origins, conditional creation, signals to the authenticator | Not applicable | by reading | Optional and not used |

### OpenID Connect Core 1.0, client checks (§3.1.3.7)

OpenID Connect Core 1.0 incorporating errata set 2. By reading only: no provider was signed in through in any stream.

11 rows: 9 met, 1 partly, 0 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| C1 | Issuer equal to the discovered one | Met | by reading | `SsoTokens.cs:235`, `SsoClient.cs:42` |
| C2 | Audience holds the client and no untrusted other one | Partly | by reading | Several audiences are accepted when `azp` names the client (`SsoTokens.cs:241`, :246); the others are not judged **Remedy:** small: refuse a token with any other audience. |
| C3 | `azp` checked when present | Met | by reading | `SsoTokens.cs:246` |
| C4 | Signature with the issuer's key | Met | by reading | `SsoTokens.cs:298` |
| C5 | Expected algorithm | Met | by reading | `SsoTokens.cs:117` |
| C6 | Expiry | Met | by reading | `SsoTokens.cs:253` |
| C7 | Issue time may bound the age | Met | by reading | Only a time in the future is refused (`SsoTokens.cs:259`); a lower bound is the client's choice, and the nonce bounds it |
| C8 | Nonce present and equal | Met | by reading | `SsoTokens.cs:269` |
| C9 | `acr` and `auth_time` when asked | Not applicable | by reading | Not asked: the second factor is the cabinet's own |
| C10 | E-mail used only when verified | Met | by reading | `SsoTokens.cs:218`, with the domain and the account's own proof |
| C11 | User identified by issuer and subject | Met | by reading | The link (ASVS 6.8.1) |

### Device Bound Session Credentials (first public draft)

W3C First Public Working Draft, 21 August 2025; the text is young and changes.

7 rows: 6 met, 0 partly, 1 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| B1 | Registration offered with a signed, bound challenge | Met | live S2/S2b | `DeviceChallenges.cs:64` |
| B2 | Proof checked: algorithm, key, signature, challenge | Met | live S2/S2b | `none`, HS256 and P-384 refused live (`DeviceKey.cs:136`) |
| B3 | A challenge is good for one session and one use | Met | live S2/S2b | Kind, family and generation |
| B4 | Renewal refused without the device's key | Met | live S2/S2b | 401, the cookies kept |
| B5 | Short cookies renewed with proofs | Met | live S2/S2b | Five minutes |
| B6 | Behaviour when the browser skips a renewal | Met | by reading | 503 `session_renewal_skipped` |
| B7 | Tried with a real browser | Not met | by reading | Only a software device was used **Remedy:** small: once a stable browser has it, sign in and copy the cookies to another machine. |

### SCIM 2.0: RFC 7643 and RFC 7644 (September 2015)

8 rows: 7 met, 1 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| M1 | 7644 §2, §7.1: TLS and an authentication scheme | Met | live S5 | A bearer token of its own (`ScimAuthenticationHandler.cs:59`) |
| M2 | §7.4: tokens of enough entropy, limited life, protected | Met | live S5 | 256 bits (`ScimToken.cs:30`), a hash kept, an end |
| M3 | §7.5.2: sensitive values not in addresses | Partly | by reading | `userName eq` filters carry an e-mail address in the query; the protocol's own search by POST is not needed by the known clients **Remedy:** small: say in the guide that proxies must not log the query of these addresses, or offer `/.search`. |
| M4 | §7.2, 7643 §9: personal data kept to what is needed | Met | live S5 | Few attributes; passwords and permissions never taken |
| M5 | 7643 §9.2: passwords neither returned nor logged | Met | live S5 | A password sent is ignored; the answer is 200 and does not say so (S5) |
| M6 | 7644 §6: a client bound to its tenant | Met | live S5 | A token opens one organization, others are 404 |
| M7 | §3.12: errors in the protocol's form | Met | live S5 | SCIM errors |
| M8 | §7.7: case and comparison of names | Met | by reading | One rule of addresses (`EmailAddress.Normalize`) |

### RFC 8058, one-click unsubscribing (January 2017)

5 rows: 4 met, 0 partly, 0 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| E1 | One HTTPS address in `List-Unsubscribe` and the `-Post` header | Met | live S5 | `SmtpEmailSender.cs:160` |
| E2 | POST works without cookies or a page | Met | live S5 | `UnsubscribeEndpoint.cs:17` |
| E3 | An opaque part that cannot be forged | Met | live S5 | `UnsubscribeTokens.cs:22` |
| E4 | GET changes nothing; no redirect of the POST | Met | live S5 | S5 |
| E5 | DKIM signature covers both headers | Not applicable | by reading | The operator's mail server signs (`docs/DEPLOYMENT.md:1036`); that both headers must be covered is not said there |

### Web push: RFC 8030, 8291, 8292

By reading only; push was off in the stack.

5 rows: 5 met, 0 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| P1 | 8291: `aes128gcm`, one record, header form | Met | by reading | `PushEncryption.cs:35` |
| P2 | New key pair and salt per message | Met | by reading | `PushEncryption.cs:61`, :62 |
| P3 | The browser's key lies on the curve | Met | by reading | `PushEncryption.cs:81` |
| P4 | 8292: ES256, audience, end within 24 hours, contact | Met | by reading | `VapidKey.cs:17`, :63 |
| P5 | 8030 §8: https to a push service, address kept secret | Met | by reading | Listed hosts only (`PushAddress.cs:20`) |

## 6. Browser security

CSP Level 3 (working draft, 8 December 2026), Trusted Types (7 October 2026), Fetch Metadata (21 September 2026), Subresource Integrity (20 March 2026), Permissions Policy (22 December 2026), Clear Site Data (30 November 2017), RFC 6797, RFC 9116, hstspreload.org.

23 rows: 12 met, 5 partly, 5 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| R1 | CSP: scripts only from the site, no inline, no eval | Met | live S1 | `SecurityHeadersMiddleware.cs:35`; enforced in a real browser on the chats page (S3c) |
| R2 | CSP: `object-src`, `base-uri`, `frame-ancestors`, `form-action` closed | Met | live S1 | Same |
| R3 | CSP: styles only from files | Partly | live S1 | `style-src-attr 'unsafe-inline'` remains for the news text; the sanitizer limits the properties **Remedy:** small: replace the allowed properties by classes, then drop it. |
| R4 | CSP: workers with narrower rules | Met | live S1 | `SecurityHeadersMiddleware.cs:49`, :62, :74; exceeds usual practice |
| R5 | CSP: reporting | Met | live S1 | `/csp-reports` |
| R6 | Trusted Types enforced | Not met | live S3/S3b | Reported only (`SecurityHeadersMiddleware.cs:43`) **Remedy:** medium: see below. |
| R7 | Fetch Metadata checked for changes | Met | live S1 | `AntiforgeryEndpointFilter.cs:36`; an absent header passes, and the token decides then |
| R8 | Fetch Metadata as a policy for every address, reads too | Partly | by reading | Reads do not look at it; Strict cookies and CORP stand instead **Remedy:** small: refuse `cross-site` for `/api` and `/media` in one middleware, with exceptions for the provider's callback and e-mail links. |
| R9 | COOP | Met | live S1 | same-origin; `window.opener` was null in a real browser (S3c) |
| R10 | CORP | Met | live S1 | same-origin |
| R11 | COEP | Not met | live S1 | Absent. It matters only for cross-origin isolation, which nothing here needs **Remedy:** small: `require-corp` in report-only first; every asset is of the site. |
| R12 | Permissions-Policy | Partly | live S1 | Five features closed (`SecurityHeadersMiddleware.cs:133`) **Remedy:** small: close the rest that is not used (display-capture, serial, bluetooth, hid, midi, clipboard-read and others). |
| R13 | RFC 6797 §7.2: never over HTTP; one field; redirect of HTTP | Met | by reading | `StrictTransportSecurityMiddleware.cs:35`, `odc.conf:107`; port 80 was not tried live |
| R14 | RFC 6797 §7.1: on every HTTPS answer (should) | Partly | by reading | Missing on answers of the proxy itself (429, 503, its error pages) **Remedy:** small: ASVS 3.4.1. |
| R15 | HSTS preload | Not met | by reading | Off by default **Remedy:** as ASVS 3.7.4: leave. |
| R16 | Clear-Site-Data at the sign-out | Met | live S2/S2b | Cache and storage; the known device stays on purpose |
| R17 | Referrer-Policy | Met | live S1 | `SecurityHeadersMiddleware.cs:132`; `no-referrer` would be stricter and nothing needs the referrer |
| R18 | Subresource Integrity | Not applicable | by reading | No asset of another origin |
| R19 | Integrity of the signing library | Met | by reading | Each script is compared with a built-in SHA-256 and runs from the checked bytes only (`eusign.worker.js`); exceeds SRI, which does not cover `importScripts` |
| R20 | `Integrity-Policy` header | Not met | by reading | Not sent, no `integrity` attributes in the page **Remedy:** small: useful mainly if a CDN ever appears. |
| R21 | RFC 9116 `security.txt` | Not met | live S1 | No file; the address answers the page with 200 **Remedy:** small: `/.well-known/security.txt` with Contact, Expires and Policy, made from settings, with a warning before it expires. |
| R22 | Framing | Met | live S1 | `frame-ancestors` and `X-Frame-Options` (`SecurityHeadersMiddleware.cs:131`) |
| R23 | A link from another site changes nothing | Partly | live S3/S3b | A real browser showed that opening a chat link created a chat and let a guest in (S3C-01, Low). The working tree fixes it (`ChatsPage.tsx`, `OpenDirectChatHandler.cs`); the deployed stack had the old code **Remedy:** small: deploy the fix and repeat S3c's four ways. |

**What enforcing Trusted Types would take.** (1) The workers start from plain addresses; that is a sink for script addresses, so
each needs a policy that admits only the three known paths. (2) The two places that insert sanitized HTML (`ArticleBody.tsx`,
`MessageItem.tsx`) need a policy whose function checks or sanitizes again, which would also give the second barrier that
S10-02 misses. (3) The editor, the PDF viewer and the signing library write HTML or load scripts by themselves; the reports
already collected at `/csp-reports` show which. (4) Every page has to be walked with the policy enforced in a test environment
before the header changes. Browsers that do not know the feature ignore it.

## 7. Input and files

OWASP Cheat Sheet Series as published on the day of reading: File Upload, XXE Prevention, SSRF Prevention, Deserialization, Mass Assignment; OWASP CSV Injection page.

20 rows: 15 met, 4 partly, 0 not met, 1 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| F1 | File upload: allow-list of extensions | Met | live S3/S3b | `AttachmentRules.cs:30` |
| F2 | Content type not trusted, signature checked | Met | live S3/S3b | `FileSignatures` |
| F3 | Name generated, the given one limited | Met | live S3/S3b | Storage keys; `Guard.FileName` |
| F4 | Size limits, also after unpacking | Met | live S3/S3b | `WorkbookGuard.cs:15`, `SafeZip.cs:20` |
| F5 | Only people with the right to upload | Met | live S6 | Permission per address |
| F6 | Stored outside the web root, on another host if possible | Partly | by reading | Outside the root and encrypted; served by the same host **Remedy:** small, and a decision: a host of its own for files is not worth its cost while everything is an attachment. |
| F7 | Antivirus or sandbox | Partly | live S3/S3b | ASVS 5.4.3 **Remedy:** small: as there. |
| F8 | Content disarmed and rebuilt | Partly | live S3/S3b | Photos are; documents are kept byte for byte, which signing needs **Remedy:** none for documents. |
| F9 | CSRF protection of uploads | Met | live S1 | The token |
| F10 | XXE: DTDs off, no resolver | Met | live S9 | Every reader (ASVS 1.5.1); the 500 for a DTD in a template (S3B-01) is fixed |
| F11 | CSV: dangerous beginnings neutralized, with full-width forms and separators | Met | live S3/S3b | `SpreadsheetText.cs:21`. The page warns that no measure survives every way of saving again |
| F12 | SSRF: allow-list where targets are known | Met | live S5 | Relay (trust list and settings), push (`PushAddress.cs:20`), directory (setting) |
| F13 | SSRF: typed addresses held to public ones, checked at the connection | Met | live S5 | Webhooks and providers through `PublicAddresses.cs:69`: resolved once, only the checked address is dialled, so a changed DNS answer gains nothing. The connection itself was not exercised live |
| F14 | SSRF: redirects and proxies off, answers limited | Met | by reading | `WebhookConnection.cs:37`, `IdentityModule.cs:147` |
| F15 | SSRF: a second barrier in the network | Partly | live S4 | `stack-egress.sh`, by hand and missing on the tested host (S4-F1) **Remedy:** small: as ASVS 13.2.4. |
| F16 | Deserialization: no types from the data | Met | by reading | ASVS 1.5.2 |
| F17 | ReDoS: time limits | Met | live S3/S3b | ASVS 1.3.12 |
| F18 | Mass assignment: contracts of their own with allowed fields | Met | live S6 | One per request; S6 sent hidden fields and none took effect |
| F19 | Mass assignment: unknown fields refused | Not applicable | live S6 | No standard read here asks for it. Judged below |
| F20 | Request smuggling at the proxy | Met | live S1 | ASVS 4.2.1 |

**Silently ignored unknown fields: is the acceptance sound?** Yes. The mass assignment cheat sheet asks for contracts that hold
only what a client may set, and ASVS 15.3.3 for a limit on the fields per action. Each request here has its own type, an unknown
name is dropped by the reader before any code sees it, and S6 sent hidden fields without effect. Refusing unknown names is not
asked for. It would show mistakes and probing sooner, and it would break clients that send a newer field to an older server.
SCIM requires tolerance of some unknown attributes anyway. If wanted, it is a small change for the cabinet's own page only; a log
line with the number of dropped names would give the same insight at less risk. The one real cost was seen in S5: an identity
system that sends a password gets a 200 and may think it was taken.

## 8. Cryptography

NIST SP 800-131A rev. 2 (March 2019), with the initial public draft of rev. 3 (21 October 2024); SP 800-57 part 1 rev. 5 (May 2020); SP 800-132 (December 2010); SP 800-52 rev. 2 (August 2019); OWASP Password Storage cheat sheet; Mozilla TLS guidelines 6.0.

22 rows: 14 met, 6 partly, 2 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| Y1 | 131A §3: signatures of 112 bits or more | Met | live S2/S2b | ES256 (128 bits); RSA 2048 the least (`JwtKeyFile.cs:17`) |
| Y2 | 131A draft rev. 3: move to 128 bits | Partly | by reading | RSA 2048 is still accepted where configured **Remedy:** small: ASVS 11.2.3. |
| Y3 | 131A §2: AES | Met | by reading | AES-256 |
| Y4 | 131A §6: RSA key transport with approved padding | Partly | by reading | OAEP-SHA256 in the platform's backup (`PlatformBackups.cs:330`); the framework wraps the Data Protection keys with PKCS#1 v1.5, disallowed after 2023 by the publication **Remedy:** medium: ASVS 11.3.1. |
| Y5 | 131A §9: hashes; SHA-1 not for signatures | Met | by reading | OCSP identifiers, the breach service's protocol and TOTP only |
| Y6 | 131A §10: HMAC keys of 112 bits or more | Met | by reading | 256 bits |
| Y7 | 131A §8, SP 800-56C: key derivation | Met | by reading | HKDF-SHA256 with a label and context per file (`EncryptedFile.cs:195`), per trail (`AuditChainKey.cs:75`), per backup (`BackupFolder.cs:40`) |
| Y8 | 57 §5.3: life spans of keys | Partly | by reading | Token key a year, with a warning; internal authority and Data Protection certificate ten years; no span for others **Remedy:** medium: ASVS 11.1.1. |
| Y9 | 57 §5.2: one purpose per key | Met | by reading | A Data Protection purpose per use, separate HKDF labels |
| Y10 | 57 §5.5, §8.3: compromise, destruction | Partly | by reading | A file key's predecessor is removed after a rotation; stolen keys in `docs/INCIDENT-RESPONSE.md`. No record of destruction beyond the audit entry of file keys **Remedy:** small: with ASVS 11.1.1. |
| Y11 | 38D: GCM nonces unique, full tag | Met | by reading | A key per file, counter, last-chunk mark, 16-byte tag (`EncryptedFile.cs:231`, :37) |
| Y12 | File format: truncated, reordered or exchanged chunks noticed | Met | by reading | The counter and mark; header and storage key are bound (`EncryptedFile.cs:195`, :370) |
| Y13 | 132: salt of 128 bits, iterations as high as bearable | Met | by reading | The framework's 16-byte salt; 220 000 |
| Y14 | Password storage: current figure for PBKDF2-HMAC-SHA512 | Met | by reading | **220 000, exactly the cheat sheet's figure: it meets the recommendation with no margin** |
| Y15 | Password storage: Argon2id preferred | Not met | by reading | PBKDF2, which NIST also names; Argon2id resists graphics cards better **Remedy:** medium, and a decision: Argon2id needs a library outside the platform. Cheaper: raise the rounds each year with the cheat sheet (older hashes upgrade by themselves). |
| Y16 | Password storage: pepper | Not met | by reading | None (N12) **Remedy:** medium: N12. |
| Y17 | Audit chain: keyed, purposes apart | Met | by reading | `AuditChain.cs:102`, :136. Whoever holds the master and the Data Protection certificate can rewrite it; only anchors kept elsewhere show it |
| Y18 | Random sources | Met | by reading | `RandomNumberGenerator` for everything secret |
| Y19 | SP 800-52: TLS 1.2 with forward-secret AEAD suites, TLS 1.3 | Met | live S1 | `odc.conf:122`, :123 |
| Y20 | SP 800-52 §3.4 and 4.2.2: revocation information | Partly | by reading | No stapling; no revocation for internal authorities **Remedy:** small: ASVS 12.1.4. |
| Y21 | TLS key exchange with a post-quantum hybrid | Partly | by reading | Left to the proxy's library (`odc.conf:118`); not measured in S1 **Remedy:** small: name the curves and check the built image. |
| Y22 | Certificates' life | Met | live S4 | Internal ones some 13 months; the public one by its authority |

**The password hash, plainly.** PBKDF2-HMAC-SHA512 with 220 000 rounds meets the current OWASP figure for that function exactly.
SP 800-132 sets only a floor of 1 000 rounds, and SP 800-63B-4 asks for a cost as high as is bearable. There is no margin: when the
cheat sheet raises the figure, the cabinet falls below it until the constant changes, after which each hash is renewed at its
owner's next sign-in. The same sheet prefers Argon2id.

## 9. Logging and audit

OWASP Logging cheat sheet and Logging Vocabulary cheat sheet, as published on the day of reading; ASVS V16 above.

16 rows: 10 met, 6 partly, 0 not met, 0 not applicable.

| Id | Requirement, in our words | Verdict | Basis | Evidence and remedy |
| --- | --- | --- | --- | --- |
| G1 | Sign-ins, right and wrong, with the way used | Met | live S2/S2b | `AuditActions.cs:9` |
| G2 | Authorization refusals | Met | live S6 | `LoggingDecorator.cs:153` |
| G3 | Session events: made, ended, reused | Met | live S2/S2b | `auth.session-*` |
| G4 | Input refused | Partly | by reading | At information level with its code; no counter that shows a probe of many refusals by one person **Remedy:** small: a metric of refusals by code and an alert in the guide. |
| G5 | Administration and changed rights | Met | live S6 | Every command, with the values before and after (`AuditChanges.cs:35`) |
| G6 | Use of sensitive data | Partly | by reading | Exports, the audit log, signed statements, downloads; not every opened document or person (the views of a document are shown to its author) **Remedy:** small: ASVS 16.3.2. |
| G7 | Uploads, scans, limits exceeded | Met | live S3/S3b | `storage.*`, 429 as warnings |
| G8 | Start, stop, settings, errors | Met | by reading | Warnings at the start (`SettingsValidation.cs:40`) |
| G9 | When, where, who, what in each entry | Met | live S4 | With one trace identifier in the log, the audit and the answer |
| G10 | Never: passwords, tokens, keys, connection strings, personal data beyond need | Met | live S4 | None found in the logs of S4 and S5; e-mail addresses are kept out of the log |
| G11 | Vocabulary: one stable name per event | Partly | by reading | Stable names of the cabinet's own (`auth.sign-in-failed`), not the published ones **Remedy:** small: a table in `docs/OBSERVABILITY.md` that maps them. |
| G12 | Tamper evidence | Met | live S4 | Append-only trigger, keyed chain, checkpoints, copies outside the database |
| G13 | The copies out of the attacker's reach | Partly | live S11 | The web and `auth` processes can delete backups and anchors (S11-02, accepted) **Remedy:** medium: write anchors from the worker only, or to storage that cannot be overwritten. |
| G14 | Time sources | Partly | by reading | ASVS 16.2.2 **Remedy:** small. |
| G15 | Monitoring and alerts | Partly | by reading | Events and conditions named; rules and contacts are the operator's and empty **Remedy:** small: ready alert rules beside the stack's logs. |
| G16 | Failure of logging is noticed | Met | by reading | `LogSinkHealth`, the readiness degraded |

## Summary

| Standard | Rows | Met | Partly | Not met | Not applicable |
| --- | --- | --- | --- | --- | --- |
| OWASP ASVS 5.0.0 | 345 | 226 | 55 | 16 | 48 |
| OWASP Top 10, edition 2025 | 10 | 5 | 5 | 0 | 0 |
| OWASP API Security Top 10, edition 2023 | 10 | 8 | 2 | 0 | 0 |
| NIST SP 800-63B-4, authentication and session management | 37 | 30 | 3 | 3 | 1 |
| RFC 9700, OAuth 2.0 security (January 2025) | 18 | 15 | 2 | 0 | 1 |
| RFC 8725 and its successor draft-10, RFC 7519, RFC 7515 | 18 | 15 | 0 | 1 | 2 |
| Cookies: rfc6265bis draft-22 and the layered-cookies draft | 6 | 6 | 0 | 0 | 0 |
| WebAuthn Level 3, duties of the relying party (§7.1, §7.2) | 15 | 14 | 0 | 0 | 1 |
| OpenID Connect Core 1.0, client checks (§3.1.3.7) | 11 | 9 | 1 | 0 | 1 |
| Device Bound Session Credentials (first public draft) | 7 | 6 | 0 | 1 | 0 |
| SCIM 2.0: RFC 7643 and RFC 7644 (September 2015) | 8 | 7 | 1 | 0 | 0 |
| RFC 8058, one-click unsubscribing (January 2017) | 5 | 4 | 0 | 0 | 1 |
| Web push: RFC 8030, 8291, 8292 | 5 | 5 | 0 | 0 | 0 |
| 6. Browser security | 23 | 12 | 5 | 5 | 1 |
| 7. Input and files | 20 | 15 | 4 | 0 | 1 |
| 8. Cryptography | 22 | 14 | 6 | 2 | 0 |
| 9. Logging and audit | 16 | 10 | 6 | 0 | 0 |
| **All rows** | 576 | 401 | 90 | 28 | 57 |

The rows of different standards overlap: one opening can appear under several. The testing guide is a map of coverage and is not
counted here.

## Openings in order of importance

118 rows are *Partly* or *Not met*. They are gathered below, the most important first. The order weighs what an attacker would
gain, how likely it is, and the effort; it is a judgement and not a score.

| # | Opening | Rows | Size | Remedy |
| --- | --- | --- | --- | --- |
| 1 | Three processes share the Data Protection keys and the database accounts, and the web and `auth` processes can delete backups and audit anchors | 13.3.2, G13 | large; medium for the anchors | Go on with the phases of ADR 0010. First let only the worker write backups and anchors, or use storage that cannot be overwritten |
| 2 | The way out of the containers is closed by a script run by hand, missing on the tested host | 13.2.4, 13.2.5, F15, A02, API8 | small | A systemd unit for `stack-egress.sh`, and a warning of the readiness when the rules are missing |
| 3 | A stolen copy of the master is open to offline guessing of passwords: no pepper, PBKDF2 at the recommended figure without a margin | N12, Y15, Y16, A04 | medium | A keyed hash over the password hash with a key outside the database, versioned. Raise the rounds with the cheat sheet each year; decide on Argon2id |
| 4 | The framework wraps the Data Protection keys with RSA PKCS#1 v1.5 and AES-CBC, disallowed by SP 800-131A | 11.3.1, Y4 | medium | An XML encryptor of the cabinet's own: RSA-OAEP-SHA256 with AES-256-GCM, reading the old form too. The wrapped keys lie only in the database, so the practical risk is low |
| 5 | No malware scan by default, a scan before the archive's size is known, readers that may differ | 5.4.3, F7, 1.5.3, API4 | small | Refuse a production start without a scanner unless a setting says so; read a ZIP's directory before the scan (S9-02); note the scanner's limits |
| 6 | No key policy, no cryptographic inventory, no plan for new algorithms, no term for most secrets | 11.1.1, 11.1.2, 11.1.3, 11.1.4, 13.1.4, 13.3.4, Y8, Y10 | medium | One document after SP 800-57 with a table held by a test; warn of the age of each secret |
| 7 | A link from another site could start a chat and let a guest in (S3C-01) | R23 | small | Fixed in the working tree: deploy it and repeat the four ways of S3c |
| 8 | Traffic behind the proxy and to the scanner is in clear, and the broker, the cache and the database are entered by passwords that do not end | 12.3.1, 12.3.3, 12.3.5, O17, 13.2.1 | medium | TLS from the proxy to the web and `auth` processes; client certificates for the broker, cache and database; clamd over a Unix socket |
| 9 | Guessing of the second factor never ends for good, and administrators need no passkey | N19, 8.4.2, A07 | medium | Refuse the authenticator after 100 failures in a row; a setting that asks administrators for a passkey (also the L3 clause of ASVS 6.3.3) |
| 10 | Breach check skipped while its service is down, with some 1300 embedded words left | 6.2.4, 6.2.12, N10 | small | Repeat a skipped check at the next right password; embed 3000 or more common passwords |
| 11 | System packages of the images are not scanned; the web image carries development settings and symbols | 15.2.1, 15.2.3, A03 | small | Scan the built images in CI, rebuild weekly, leave both out of the publish; build the stack from attested releases |
| 12 | Alerts, clocks, a second place for logs | 16.1.1, 16.2.2, 16.4.3, A09, G4, G11, G14, G15 | small | A table of logs per layer, time synchronization in the guide, a collector on another machine, ready alert rules, a metric of refusals |
| 13 | Reads of changed rights lag up to a minute (the auth-context part was withdrawn with S2B-01: an ended session gets the anonymous answer at once); a session that changes network and browser goes on | 7.4.1, 8.2.4, 8.3.2, 8.3.3 | small to medium | Send the cache drop as a signal; ask for the factor again when both change |
| 14 | Trusted Types are only reported | R6 | medium | Three policies (workers, sanitized HTML, libraries), a walk of every page, then enforce |
| 15 | Data has no levels, chats and accounts of leavers no term, files keep their metadata, people are searched by GET | 14.1.1, 14.1.2, 14.2.4, 14.2.7, 14.2.8, 14.2.1, M3 | medium | A classification with a matrix of measures; terms per kind; strip HEIC and GIF and say what is kept; searches of people by POST |
| 16 | Recovery rests on e-mail and an administrator's judgement; one address for notices, without a contact | 6.3.6, 6.4.4, N24, N28, N29 | small to medium | Rules for recognizing a person, a reason in the reset, a contact in every letter, a second address, a call for new recovery codes |
| 17 | No limit of parallel sessions, and none documented | 7.1.2 | small | Decide; better a limit where the oldest ends |
| 18 | Personal data lies in plain columns; memory is not encrypted; keys live in the processes | 11.7.1, 11.7.2, 13.3.1, 13.3.3 | large, operator | Encrypt taxpayer numbers with a keyed hash for the search; disk and memory encryption by the host; a secret store for the stack. Hardware keys are deferred by the owner |
| 19 | Answers of the proxy itself lack HSTS and CSP; port 80 redirects the API too | 3.4.1, 3.4.6, 4.1.2, R14 | small | Add the headers in the named locations; refuse `/api/` on port 80 |
| 20 | `security.txt` is missing | R21 | small | A file made from settings, with a warning before it ends |
| 21 | Certificates: no revocation information, curves not pinned, no Encrypted Client Hello | 12.1.4, 12.1.5, Y20, Y21 | small, operator | Stapling where the authority offers it, or short-lived certificates; check the key exchange of the built image |
| 22 | Passkey keys are not protected against a change in the database | 6.7.1 | medium | A keyed hash over account, credential and key |
| 23 | Tokens of the provider with a second, unknown audience are accepted | C2 | small | Refuse them |
| 24 | RSA of 2048 bits and a few codes below 128 bits | 11.2.3, 11.5.1, Y2 | small | 3072 bits for a configured token key; one character more for the invitation |
| 25 | Rules spread over guides | 2.1.1, 2.1.2, 5.1.1, 6.1.2, 8.1.2, 8.1.3, 8.1.4, 13.1.3, 15.1.4, 15.1.5 | small | Six short tables: input rules, uploads, protected fields, context attributes, outside services, risky components |
| 26 | Symbolic links in archives are not refused; files share the site's host | 5.2.5, F6 | small | Refuse such entries at the upload; the host is a decision |
| 27 | Browser details | 3.1.1, 3.7.3, 3.7.5, 4.1.1, 14.2.5, R3, R8, R11, R12, R20 | small | Document the features needed and check them at the start; charsets; 404 for unknown paths; more features closed; a Fetch Metadata rule for reads |
| 28 | Opened personal data is not audited each time | G6 | small | Audit the opening of chosen kinds |
| 29 | HSTS preload | 3.7.4, R15 | none advised | The list's own site no longer recommends it |
| 30 | Waits for the platform or a decision, no action advised now | 2.4.2, 4.1.5, 6.2.8, 6.5.5, 7.5.1, 10.3.5, O13, J3, B7, F8 | none, or later | Each row says why |

## Not assessed, and why

- **The running system.** This stream sent no request; every live statement rests on another stream's report.
- **The fixes made after the tests.** They were read in the working tree and not tried on the stack, and no build or test was run.
- **Real devices and providers**: sign-in through an OpenID provider or a directory, push, Telegram, delivery of a webhook to a
  receiver, storage in S3, a passkey of a real device, device-bound sessions in a real browser. No stream had them.
- **The browser pass S3c** left one thing untried: a PDF near the strict reader's limits in the signing window (S10-06), which needs a
  qualified key to open.
- **A public deployment**: its certificate, DNS, mail signing, host hardening, clocks, alerts and who receives them.
- **Port 80**: the redirect was read in the configuration and not tried.
- **Request smuggling of the CL.0 kind** was not excluded by S1.
- **The framework's own checks** (WebAuthn, TLS, Data Protection's formats) were taken as documented. Its source was read only for the
  wrap of the key ring, on the development branch of the public repository, which may differ from the version in use.
- **Signing**: readers of signatures belong to stream S9; national algorithms and the signing library were not judged here.
- **Parts of the sources not read for this report**: RFC 9700 §4.15 to 4.18. For JWT the existing requirement table of the
  repository was compared with the code; it names its own unread parts. The specifications in draft may still change.
- **Standards without a date on the page**: the OWASP cheat sheets and Top 10 2025 are cited as published on 28 December 2026.
