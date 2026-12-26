# Roles of a process: the site and the worker

The cabinet can run as one process (as before) or as web processes and a worker. Both are the same executable with the same
settings; `Hosting:Role` alone tells them apart. Nothing described here has been built or run yet.

**An operator of a single process has nothing to do**: without the new settings everything works as before.
An operator of several servers without `Realtime:Redis:ConnectionString` does: the start used to warn and now refuses.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Hosting:Role` | `All` | `All`: everything in one process. `Web`: the API, the live hub, the sign-in and the client's page. `Worker`: the background work; it answers only `/health/live` and `/health/ready`. Any other value ends the start with exit code 2. |
| `Organizations:Processes` | `Organizations:Servers` | Every process that opens the databases, workers included; the same number in each. |
| `Organizations:Servers` | `1` | The processes that answer requests (`All` and `Web`), as before; it divides the rate limits. |

One web process with one worker: `Organizations:Servers=1`, `Organizations:Processes=2` in both.

`Organizations:Processes` decides the connection limits of the PostgreSQL roles, the warning about `max_connections`, the
warning about a backup folder that is not shared (`Organizations:BackupRootShared`) and whether Redis is required.

The start refuses, in every environment:

- fewer `Processes` than `Servers`;
- the role `Web` or `Worker` while `Processes` equals `Servers`;
- more than one process without `Realtime:Redis:ConnectionString`: what a worker sends would reach no browser.

## What a worker needs

- The databases (all three accounts), the Data Protection certificate, the e-mail settings, and the private files and the
  backup folder shared with the web processes. It holds the same secrets as they do, except the next one.
- **No signing key of the tokens.** `Authentication:Jwt:SigningKeyPath` and `HardwareKey` are neither needed nor checked, and
  no key is made in `App_Data/keys`; code that asked for the key there would fail.
- The same `Realtime:Redis:*`, `ChannelPrefix` included. The worker maps no hub. It sends through the hub's own type
  (`LiveHub`), from whose name SignalR derives the names of the channels, so they equal those of the web processes.
- A port for its health, for example `ASPNETCORE_HTTP_PORTS=8081`; keep it inside the network. `AllowedHosts` holds for
  the probes too: a probe sends an allowed `Host` header.

The operator's commands work in either role: they start no background service.

## Where every background service runs

`AddBackgroundWork<T>(WorkPlace.…)` replaces `AddHostedService`, which is banned (`src/BannedSymbols.txt`). A process with the
role `All` runs all of them. `BackgroundWorkTests` holds this table to the code.

| Service | Module | Place | Why |
| --- | --- | --- | --- |
| `MemberRepairService` | Platform | every | its queue is in the memory of the process that saved the account |
| `DeferredOrganizationsService` (new) | Platform | every | what a start put off is in the memory of that process |
| `BrokerService` | Platform | every | each process keeps its own connection to the broker; registered only with `Broker:Host` |
| `OrganizationCreationService` | Platform | worker | creations and deletions are in the registry |
| `BackupService` | Platform | worker | requests and runs are rows of the master |
| `AuditCheckpointService` | Platform | worker | the trails are in the databases; its health is shown where it runs |
| `OutboxDispatcher` | Platform | worker | due messages are rows; it sweeps every minute |
| `MediaCleanupService` | Platform | worker | rows and shared files |
| `SmtpEmailSender` | Platform | worker | the queue is a table, read every 15 s |
| `RefreshTokenCleanupService` | Platform | worker | rows |
| `SignInGuardCleanupService` | Platform | worker | rows |
| `JwtKeyMonitor` | Platform | web | the key is only there |
| `UnscannedUploadsNotice` | Platform | web | speaks of the uploads this process takes |
| `ActivationCleanupService` | Identity | worker | rows |
| `ApiKeyRetentionService` | Integrations | worker | rows |
| `WebhookDeliveryService` | Integrations | worker | deliveries are leased rows |
| `NotificationRetentionService` | Notifications | worker | rows |
| `NotificationDeliveryService` | Notifications | worker | deliveries are leased rows |
| `NotificationDigestService` | Notifications | worker | claimed in the master |
| `TelegramPollingService` | Notifications | worker | a lease in the master |
| `DeadlineReminderService` | Documents | worker | unique marks in the databases |
| `RouteUpkeepService` | Documents | worker | rows |
| `ExternalUpkeepService` | Documents | worker | rows |
| `DocumentIndexingService` | Documents | worker | a lock per organization |
| `DestructionService` | Documents | worker | a lock per organization |
| `CaseFileIntegrityService` | Documents | worker | its alerts are in memory, so their health check is there too |
| `CaseEvidenceService` | Documents | worker | a lock per organization; its alerts are in memory, so their health check is there too |
| `AppealRetentionService` | Documents | worker | rows |
| `SignedFileRetentionService` | Documents | worker | rows and shared files |
| `TrustListRefreshService` | Documents | web | signatures are verified there, with the list in that process's folder |
| `SigningLibraryCheckService` | Documents | web | checks the files served to browsers |
| `ConversionCheckService` | Documents | web | conversions run in requests |
| `LiveSignInCheckService` | Host | web | closes the connections open in this process |

`OrganizationCreationService` used to do two things. It keeps the creations and deletions; `DeferredOrganizationsService` prepares
the organizations whose lifecycle lock the start of this very process did not get.

## Readiness

| Check | web | worker |
| --- | --- | --- |
| `databases`, `storage`, `backups`, `live-backplane` (with Redis), `log` | yes | yes |
| `antivirus`, `jwt-key`, `signing` | yes | no |
| `documents-integrity`, `documents-evidence` | no | yes |

Watch both processes: dead outbox messages and broken audit chains found by the background work are counted in the worker's
memory. A damaged file noted by an administrator in the web process clears the worker's readiness at its next round.

## What changes in time

A signal wakes only the process it is raised in. Across processes the work is found by the regular look at the database:

| Work | At most |
| --- | --- |
| an e-mail | 15 s |
| the creation of an organization | 30 s, and a minute until every process knows it |
| a requested backup, a message left in the outbox, a webhook | 1 min |
| closing the live connections of a sign-in that ended in another process | 30 s |

## Two processes starting together

Both prepare the databases. The one that takes the start's lock (`MasterLocks.Start`) first migrates and seeds; the other waits
for the lock, then finds the migrations applied and the seeded rows there. A missing master database is created under a lock of
its own. This follows from reading the code; it has not been tried with two processes.
