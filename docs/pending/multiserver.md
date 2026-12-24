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
