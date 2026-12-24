# Notifications outside the cabinet (e-mail)

Module Notifications, feature `Delivery`. A person chooses, for every category of notifications, whether to be told by
e-mail at once, in a daily digest or not at all. The event handlers know nothing of it: `Notifier` saves the
notifications as before, and `DeliveryPlanner` adds to the same save what also has to leave the cabinet.

## Preferences

They belong to the account, so they live in the master database; the module Notifications keeps them because it owns the
kinds and their categories. `NotificationCategories.Of` is the only place that maps a kind to a category. A kind nobody
decided falls into one by its name (`DocumentTo…` waits for the person, any other unknown one is the progress of a
document), and `DeliveryRulesTests` fails until it is decided.

| Category (API and database) | In the brief | Without a row |
| --- | --- | --- |
| `DocumentsAction` | documents-action | `Immediately` |
| `DocumentsProgress` | documents-progress | `Digest` |
| `Chats` | chats | `Off` |
| `News` | news | `Off` |
| `Requests` | requests | `Immediately` |

The digest comes at 9:00 Kyiv time unless the person chooses another hour (0–23); the main switch is on.

`TicketCreated` is not carried by this channel: `TicketMail` of the module Communication already writes to everyone who
handles requests, whatever they chose here.

## Tables

Master:

- `notification_settings` (`user_id` PK and FK to `users`, cascade; `email_enabled`; `digest_hour`, checked 0–23);
- `notification_preferences` (`user_id` + `category` PK; `email`: the mode of that channel — another channel is another column);
- `notification_digests` (`user_id` PK; `last_run_on`, `claimed_until`, `last_digest_at`);
- `notification_emails` (the key of an immediate e-mail, `user_id`, `entity_id`, `queued_at`): the limits and the
  protection from a second e-mail. Deleted after two days.

Organization:

- `notification_deliveries` (`notification_id` + `channel` unique, FK to `notifications`, cascade; `state`:
  `Waiting`, `Sent`, `Deferred`; `created_at`; `claimed_until`), with a partial index of the waiting ones.

`DeliveryTraces` (`IAccountTraces`) deletes an account's rows of the master when it is erased, in the save of
`AccountAnonymization`.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Notifications:Email:Delay` | `00:02:00` | An immediate e-mail waits this long and goes only if the notification is still unread |
| `Notifications:Email:ItemInterval` | `00:10:00` | At most one e-mail per person and item in this time |
| `Notifications:Email:MaxPerHour` | `20` | At most so many immediate e-mails per person in an hour |
| `Notifications:Email:DigestLines` | `30` | Lines of a digest; the rest is counted |
| `Notifications:Email:DigestDays` | `30` | How old an unread notification a digest still lists |
| `RateLimits:NotificationSettings` | `30` | Changes of the settings per person and minute |
| `RateLimits:NotificationUnsubscribe` | `120` | Requests of unsubscribe links per address and minute |

What exceeds the interval or the hour's limit becomes `Deferred` and goes into the next digest.

## API

- `GET` / `PUT /api/v1/notifications/settings`: one's own, audited as `notifications.settings-changed`.
- `GET /api/v1/notifications/unsubscribe?token=`: changes nothing, redirects to the page `/unsubscribe#token=…`.
- `POST /api/v1/notifications/unsubscribe?token=`: the one-click address of RFC 8058, without a sign-in, a cookie or the
  antiforgery token; audited as `notifications.unsubscribed`; 400 `unsubscribe_invalid`.

The token (Data Protection, purpose `ODC.Notifications.Unsubscribe.v1`) holds the account's identifier, the category or
"all" and the time of issue, and works for 90 days. It can only stop e-mails. An account that is gone gets the same answer
as an existing one. The visible link of the e-mail keeps the token in the fragment, which no server or proxy sees; the
address in `List-Unsubscribe` has to carry it in the query, so a reverse proxy's access log may record it.

## Background work

- `NotificationDeliveryService`, every minute: visits every ready organization, claims due deliveries for 5 minutes
  (`FOR UPDATE SKIP LOCKED`), reads the account and its choice again and queues the e-mail in the master's outbox.
- `NotificationDigestService`, every minute: claims for 10 minutes pages of 50 accounts whose hour has come and whose
  digest of the day was not made, reads each organization once per page and saves the e-mail together with the end of the
  claim. The claiming query reads the accounts once a minute.

## Failures

No transaction spans both databases, so the order of the saves decides:

1. The delivery is saved with the notification (organization). A crash before it leaves neither.
2. The e-mail and its key are saved together (master), under an advisory lock of the person.
3. The delivery is marked `Sent` (organization). A crash between 2 and 3 leaves it claimed; after the claim runs out the
   key is found and it is only marked: no second e-mail.

- The preferences cannot be read while a notification is saved: every delivery is planned, and the choice is read again
  before anything is sent. A notification never fails because of an e-mail.
- E-mail is not configured: nothing is planned; what waited is dropped.
- A delivery fails for a day: it becomes `Deferred` and goes into the digest.
- An organization does not answer: its immediate e-mails wait. A digest is sent without it, and its unread notifications
  that came before that digest appear in the next one that has something newer.
- An address that is not proven or a blocked account gets nothing.

## Another channel

Implement `INotificationChannel`, register it in `NotificationsModule.AddDelivery`, add a value to `NotificationChannel`, a
column to `notification_preferences` and its case to `DeliveryPreferences.ModeOf`. The planner and the deliveries take it
as it is; the handlers do not change.
