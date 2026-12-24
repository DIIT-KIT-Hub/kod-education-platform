# Notifications in browsers (Web Push) and in Telegram

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/DEPLOYMENT.md`, `docs/SECURITY.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

Both are an `INotificationChannel` beside e-mail (`NotificationChannel.Push`, `.Telegram`) in the module Notifications, under
`Push/` and `Telegram/`. Everything is asked again at the delivery, as for an e-mail: still unread, still chosen, still a
member or an admitted guest, an active account.

| Address | What it does |
| --- | --- |
| `GET /api/v1/notifications/push` | the cabinet's public key (null while off) and the person's browsers, each by the SHA-256 of its address |
| `POST /api/v1/notifications/push` | turns the notifications on in a browser |
| `DELETE /api/v1/notifications/push/{id}` | turns one of one's own browsers off (404 for anybody else's) |
| `POST /api/v1/notifications/push/removals` | the same by the address of the browser (signing out) |
| `POST /api/v1/notifications/push/test` | a test notification to every browser of the person |
| `GET /api/v1/notifications/telegram` | whether there is a bot, its name, since when a chat is connected |
| `POST`, `DELETE /api/v1/notifications/telegram/link` | a personal link to the bot; disconnecting |
| `GET /api/v1/notifications/{id}` | one notification of one's own, whichever organization keeps it (the button of a Telegram message) |
| `GET`, `PUT /api/v1/notifications/settings` | carry `push` and `telegram`; a channel left out of a `PUT` stays as it is |

No new permission: every request concerns the person's own data. None of the addresses is open to API keys.

## Privacy: what leaves the cabinet

- **No channel quotes content**: no text of a message or comment, no file name, no name of a person.
- **A push message** is encrypted for that one browser (RFC 8291), so it names the item as the e-mail does; of a chat it says
  only that there are messages, since a chat is often called by a person's name.
- **Telegram reads every message of a bot.** A message holds the kind of event in general words and a button to
  `/notifications/open/{id}`: never a title, number, organization or name, nor the organization's code in the address. The
  settings page and the manual tell the person so. Do not weaken this.

## Rules

- `Immediately` or `Off` per category; no digest. By default a channel tells what asks something of the person and of the
  requests to the support, and only once the person connected it.
- The limits of e-mail hold for each channel: one message per item within `ItemInterval`, `MaxPerHour` per person. A row of
  `notification_messages`, written under an advisory lock before the sending, keeps a repeated delivery from sending twice.
- A service that is down leaves the delivery for a later round, a day at most; after a failure its host is left alone for 1
  to 15 minutes. Neither channel degrades the readiness; failures are throttled warnings with their count.
- **Push**: only hosts of `AllowedHosts` over https on port 443, connected through `PublicAddresses` without redirects, a
  proxy or cookies, checked when a browser gives its address and again before every message. 404 and 410 remove the
  subscription, and so do 20 failures in a row (one counted an hour). At most 10 browsers per person. A browser belongs to
  whoever turned it on last.
- **The VAPID key** is a P-256 key the server makes at the first use, kept in `platform_secrets` (`web-push`) under Data
  Protection. Losing it ends every subscription: the browsers have to turn the notifications on again.
- **Telegram** is read by long polling, so nothing has to reach the server from outside. One server reads at a time (a lease of
  90 s in `telegram_bots`). The code of a link is 256 random bits, kept as a SHA-256, works once within 10 minutes, and only
  while the account's security stamp is the same. A chat belongs to one account, an account has one chat. The owner is told of
  a connection by e-mail. `/stop`, the profile, blocking the bot and erasing the account disconnect. A stranger gets one line
  of help, a group nothing. The code is not a Data Protection token, since Telegram takes at most 64 characters.

## Settings (checked at the start)

| Setting | Default | What it does |
| --- | --- | --- |
| `Notifications:Push:Subject` | none: off | the contact a push service may write to: `mailto:` or an https page |
| `Notifications:Push:AllowedHosts` | Google, Mozilla, Apple, Microsoft | the hosts of push services, `*.` for every host under one; a list replaces the default one |
| `Notifications:Telegram:BotToken` | none: off | the token of the bot; a secret (user secrets, an encrypted credential) |
| `Notifications:Telegram:BotName` | none | the user name of the bot without `@` |
| `RateLimits:NotificationPushChanges` | 60 | browsers one person turns on or off in an hour |
| `RateLimits:NotificationPushTests` | 5 | test notifications of one person in 10 minutes |
| `RateLimits:NotificationTelegramLinks` | 20 | links to the bot one person asks for in an hour |

### Creating the bot (operator)

1. Write `/newbot` to `@BotFather` in Telegram and choose a name and a user name.
2. Turn the groups off: `/setjoingroups`, *Disable*. The bot answers none anyway.
3. Put the token into the secrets as `Notifications:Telegram:BotToken` and the user name into `Notifications:Telegram:BotName`.
4. Allow the server to reach `api.telegram.org:443`, and the hosts of the push services for the browsers.
5. Use a bot of its own for every installation: two that read one bot take each other's commands.

A token that leaked is replaced by `/revoke` in `@BotFather`. The connected chats stay, since the bot is the same.
`Email:SiteUrl` must be a public https address: Telegram refuses a button to `localhost`.

## Audit

`notifications.push-key-created`, `notifications.push-subscribed`, `notifications.push-unsubscribed`,
`notifications.telegram-linked`, `notifications.telegram-unlinked`. The address and keys of a browser and the number of a chat
are masked. The bookkeeping (`notification_messages`, `telegram_link_codes`, `telegram_bots`) is not recorded.

## Database (a migration is needed)

Master:

- `push_subscriptions`: unique `endpoint`, index (`user_id`, `created_at`), a check of `failures`.
- `telegram_links` (key `user_id`, unique `chat_id`), `telegram_link_codes` (key `user_id`, unique `code_hash`), `telegram_bots`.
- `notification_messages`: what was sent through these channels, for the limits; cleaned with the e-mails' rows.
- `notification_preferences`: nullable `push` and `telegram`, checks that neither is a digest.

Organizations: `ck_notification_deliveries_channel` takes the two channels.

## Client

- `public/push-worker.js`, registered only when the person turns the notifications on, with a policy of its own that allows no
  connection (`SecurityHeadersMiddleware.PushWorkerContentSecurityPolicy`). It opens only addresses of the cabinet.
- `shared/push`: the browser (`browserPush`), the requests (`pushApi`), turning on and off (`pushDevice`).
- **`Clear-Site-Data` ends a subscription.** The answer to an ended sign-in empties the storage, the service worker with it. The
  cookie `__Host-odc.push` (the SHA-256 of the subscription's address, nothing of the person) stays, and `renewPush` in the
  shell subscribes again once the same person signs in. A delivery in between gets a 410 and removes the browser: then the
  person turns it on again. Signing out removes the cookie and the subscription, waiting 3 s at most.
- `/notifications/open/:id` marks a notification read and opens its item in its organization.
- Client texts wait in `src/ODC.Client/src/locales/pending/channels.json`.

## Threat model

| New party | What it learns | What it could do |
| --- | --- | --- |
| Push services (Google, Mozilla, Apple, Microsoft) | the server's address, the contact, when a browser gets a message and how long it is | delay or drop messages; it can neither read nor forge one |
| Telegram | the chat and account of a person, the kind of every event and when, the site's address, a random identifier | read, drop or forge messages in the chat; the link opens nothing without a sign-in |

- **A browser names the address the server calls** (SSRF): the list of hosts, public addresses only, no redirects.
- **A link to the bot opened by somebody else** connects their chat: it lives 10 minutes, works once, the owner gets an e-mail,
  and the messages name nothing.
- **A stolen bot token** lets its holder write to the connected chats and read the commands, one-time codes among them. It gives
  no way into the cabinet.
- **A shared computer**: signing out ends the notifications; a sign-in that only timed out leaves them until the cabinet is
  opened again.
- **A restored backup of the platform** may bring back a chat or a browser disconnected since; the person disconnects it again.
