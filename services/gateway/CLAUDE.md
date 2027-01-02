# CLAUDE.md — services/gateway (the notification gateway)

A process of its own that alone holds the token of the cabinet's Telegram bot and alone speaks to Telegram. It has no
database, no key of the cabinet and no memory of anything: who is told what, and what a message may say, is decided in the
cabinet (module Notifications, `Telegram/`). It has its own solution (`ODC.Gateway.slnx`) and the versions, analyzers and
conventions of the repository's root. The cabinet uses it only with `Gateway:Url`; why it exists: ADR 0013
(`docs/adr/0013-notification-gateway.md`), how it is deployed: `docs/STACK.md`, `docs/DEPLOYMENT.md`.

```bash
dotnet build services/gateway/ODC.Gateway.slnx -c Lead
dotnet test services/gateway/tests/ODC.Gateway.Tests -c Lead --no-build
# The image, from the root of the repository (linux/amd64):
docker build -f services/gateway/Dockerfile -t odc-gateway:trial .
```

## Rules

- **Of the cabinet it references the two leaf libraries alone** (`ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_libraries`):
  `src/ODC.Channels.Core` (the Bot API and the protocol, which a cabinet without a gateway runs itself) and
  `src/ODC.Processing.Core` (the mutual TLS, the lanes, `MemoryDumps`; the name is historical). Never copy security code here.
- **The cabinet calls the gateway, never the reverse**: commands are pulled. A channel whose vendor calls in would keep a small
  bounded buffer here, behind the same kind of address.
- **It remembers and decides nothing**: the offset comes with every request. A rule about people belongs into the cabinet.
- **The token is in no line of the log and no answer.** It is a part of Telegram's addresses, so never log an address, nor an
  exception or its message: the type of the exception is all (`RequestGate`, `ServiceLogTests`). The HTTP client is not one of
  the factory, whose loggers write addresses. Nor does the log hold a chat or a text.
- **It calls `api.telegram.org` alone**, and no setting changes that: a setting would be a way to send the token elsewhere. Only the
  tests put a handler in its place (`GatewayApplication.Build`).
- **One way in**: port 8443, HTTP/2, a client certificate of the configured authority with an allowed common name
  (`ClientGate`), asked in the handshake and again by `RequestGate`; `/health/live` is no exception.
- `Program` calls `MemoryDumps.Disable` first. A setting it refuses, a missing certificate or a file without a token ends the
  start with exit code 2, without repeating what the file holds.
- Tests (`tests/ODC.Gateway.Tests`) run the real gateway on a free port with certificates made in memory and a function in the
  place of Telegram (`StubTelegram`).

## Protocol (`src/ODC.Channels.Core/Protocol`)

JSON of at most 64 KB with a declared length, names in camel case, enums by their names; a missing, repeated or mistyped value is
refused (`GatewayJson`).

| Request | Answer |
| --- | --- |
| `POST /v1/telegram/updates` `{ "offset" }` | 200 `{ "updates": [{ "updateId", "chatId"?, "chatType"?, "languageCode"?, "text"? }] }` after at most 25 s (35 s while Telegram is slow); the text cut to 256 characters, an update it cannot read keeps its number alone |
| `POST /v1/telegram/messages` `{ "chatId", "text", "button"?: { "text", "url" } }` | 200 `{ "outcome": "Taken" \| "Blocked" \| "Refused" \| "Unavailable", "retryAfterSeconds"? }`; a message whose button Telegram refuses goes once more without it |
| `GET /health/live` | 200; says nothing of Telegram |

A request may carry `ODC-Trace-Id`. An answer without a result names the reason in `ODC-Outcome` (`GatewayOutcomes`):

| Status | `ODC-Outcome` | What the cabinet makes of it |
| --- | --- | --- |
| 400 | `invalid_request`, `invalid_text` (over 1024 characters, a control character but a line feed) | the message is refused for good |
| 400 | `invalid_button` (not https, or a host not in `Telegram:LinkHosts`) | sent again without the button |
| 409 | `poll_in_progress` | the next round of the reader asks again |
| 502, with `Retry-After` when Telegram named one | `telegram_unavailable` | the same |
| 502 | `telegram_token_refused` (Telegram answered 401 to the reader: the token is revoked or replaced) | the same, and the cabinet's readiness is degraded (`telegram-token`) until an answer comes again |
| 503 with `Retry-After` | `gateway_busy` | the channel pauses, the notification is sent later |
| 403 (a stranger), 411, 413, anything else, no answer | — | the channel pauses; 413 refuses the message |

A 401 of Telegram to a message is `{"outcome":"Unavailable"}`, never a refusal of that message: the token is the gateway's
trouble, and the notification waits for the next one (review R17-02).

A change of the protocol is deployed on both sides together: there is one version and no negotiation.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Tls:CertificatePath`, `Tls:KeyPath`, `Tls:ClientAuthorityPath` | empty | PEM files, all needed |
| `Tls:AllowedClients` | `odc-worker` | common names; a cabinet of one process gets a certificate and a name of its own here |
| `Telegram:BotTokenPath` | empty | the file with the token, needed; read at the start alone, so restart the service after a change |
| `Telegram:LinkHosts` | empty | the hosts a button may lead to; empty admits every one. Compared in the ASCII form (`xn--`), so a name in another script may be written either way; one without such a form refuses the start |
| `Telegram:ConcurrentMessages` | 8 (1–64) | messages at once; the next one is 503 |
| `Logs:FilePath`, `RetainedFiles`, `MaxFileMegabytes` | empty (the image: `/var/log/odc/gateway-.log`), 14, 50 | CLEF with `Service=gateway`; the console always |

**What remains**: whoever takes the gateway over writes to the connected chats as the bot and reads what people send it, the
one-time codes of links among them; it opens nothing of the cabinet. It ran against the real Telegram on 2027-01-02; what
that run left unchecked is in `docs/OPEN-QUESTIONS.md`.
