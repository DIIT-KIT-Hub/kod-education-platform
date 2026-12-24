# Several servers: live messages through Redis; scheduled backups and their status

Notes for merging into `CLAUDE.md`, `src/ODC.Web/CLAUDE.md`, `docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`,
`docs/ORGANIZATION-DATABASES.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## Part A. The backplane of the live messages

With several servers behind one address a person's browser is connected to one of them, and a chat message or a notification
sent on another server did not reach it until the page was read again. A Redis both servers are connected to passes such
messages on (`Microsoft.AspNetCore.SignalR.StackExchangeRedis`). One server needs none.

| Setting | Default | What it does |
| --- | --- | --- |
| `Realtime:Redis:ConnectionString` | empty: no backplane | the connection string of StackExchange.Redis: `redis.example.gov.ua:6380,ssl=true,password=…`. A secret: user secrets, or the systemd credential `Realtime__Redis__ConnectionString`. The log names only the host and port |
| `Realtime:Redis:ChannelPrefix` | `odc` | the beginning of the channels' names: the same on every server of one cabinet, another one for another cabinet on the same Redis |

- Outside Development a Redis on another machine needs `ssl=true`; else the start is refused (exit 2), like PostgreSQL
  without `VerifyFull`. The messages of the chats travel through it.
- `Organizations:Servers` above 1 without a backplane is a warning at every start, no refusal: everything works, but live
  messages reach only people connected to the server that sends them.
- `/health/ready` is degraded while the backplane is configured and this server is not connected to it (`live-backplane`).
  A Redis that is down stops nothing: the server goes on trying, and pages show the changes when they are read again.
- Redis keeps nothing (publish and subscribe only): no backup, no persistence needed. Give it a password, and let only the
  cabinet's servers reach it: whoever may subscribe reads the live messages.
- The load balancer must still send one browser's requests of the live connection to one server (sticky sessions), unless
  only WebSockets are used: the backplane does not remove that need of SignalR.

**What stays per server**, with the backplane too: the limit of a person's live connections (`LiveConnections`,
`RateLimits:LiveConnections` on each server) and of typing signals (`TypingSignals`). An ended sign-in closes its
connections at once on the server that ended it and within 30 s on the others (`LiveSignInCheckService` asks the
database): this does not go through Redis.

For the threat model: a new asset in transit (the texts of chats and notifications through Redis) and a new trust boundary
(server ↔ Redis).

## Part B. Scheduled backups and their state

The operator's commands `backup CODE|platform|--all` stay as they were. Beside them a background service (`BackupService`)
makes the same backups by itself, every backup is recorded, and the platform's administrators see the records.

| Setting | Default | What it does |
| --- | --- | --- |
| `Organizations:Backups:Schedule:Enabled` | `false` | turns the daily backups on |
| `Organizations:Backups:Schedule:Hour` | 2 | the hour in Kyiv time |
| `Organizations:Backups:Schedule:KeepDaily` / `KeepWeekly` / `KeepMonthly` | 7 / 4 / 6 | how many days, weeks and months keep a scheduled backup |
| `Organizations:Backups:Schedule:VerifyAfter` | `true` | reads each backup back whole after it is made |
| `Organizations:Backups:WarnAfterHours` | 36 | the age at which the newest good backup is a warning |
| `RateLimits:BackupRequests` | 10 | how many backups one administrator may ask for in an hour |

**One server at a time.** A round runs every minute, and at once when somebody asks for a backup. The server that has work
takes the advisory lock `MasterLocks.BackupWork` of the master, so several servers never back up the same thing. The lock is
one more session outside the pools while backups are made. The platform goes first (its database holds the keys of the others), then every active
organization; a failure is logged as an error and audited, waits for the next day (or for a request on the page), and stops
nothing else. One a stopped server interrupted is made again, up to three attempts a day. A suspended organization is not on the schedule.

**The record** is the master's table `backup_runs`: what, who began it (`Scheduled`, `Operator`, `Administrator`), when, the
outcome (`Queued`, `Running`, `Succeeded`, `Failed`, `Interrupted`), the folder's name, the size, when it was read back and
the problem. The operator's commands write it too. Rows go after a year. A run a stopped server left is recorded as
interrupted by the next server that takes the lock. The audit trail gets `organizations.backup-made`, `-failed`, `-requested` and
`platform.backup-made`, `-failed`, `-requested`.

**What is deleted.** Only folders whose name ends with `-scheduled`, whose manifest reads and names that very organization
(or this platform's database). Backups made by hand or asked for on the page, those of another installation, links and folders
still being written are never touched; a scheduled backup that did not read back is neither counted as kept nor deleted.

**API** (all `administration.all`): `GET /api/v1/backups` (`OrganizationId`, `Platform`, `Page`, `PageSize`; newest first),
`GET /api/v1/backups/status` (the newest good and the newest run of the platform and of each organization),
`POST /api/v1/backups` (`{ "organizationId": … }`, null for the platform): a fresh confirmation by the second factor, 202, made
by the background service also while the schedule is off; 409 `backup_in_progress`, 409 `backup_unavailable`.
The pages are `/admin/backups` and the card «Резервна копія» of an organization.

**No restore button, on purpose.** A restore replaces everything written since the backup and needs the organization
suspended; the platform's needs an empty master and the certificate. It stays the operator's command (`restore`), run by a
person who sees the server.

**Readiness.** With the schedule on, `/health/ready` is degraded (`backups`) while the newest *scheduled* run of the platform or
of an active organization failed, has a problem or is older than `WarnAfterHours`. Backups by hand do not quiet it: they do
not show that the schedule works. The page counts every backup.

**What the operator still has to do**

- Copy `Organizations:BackupRoot` off the machine regularly: a backup beside the data does not survive the server. The
  cabinet copies nothing anywhere.
- Keep the Data Protection certificate (with its private key) apart from the backups: the platform's backup is encrypted for
  it, and without it neither that backup nor, with the master lost, any organization's can be restored.
- With several servers keep `BackupRoot` on storage they share, or the backups are spread over the servers and each deletes
  only the old ones it sees.
- Leave room for the kept backups: up to 17 of each target by default, each with all its files.
- `pg_dump` of the server's major version must be reachable by the service, not only by the operator's account.
- Try a restore on another machine from time to time: reading a backup back shows that it is whole, not that the procedure works.
