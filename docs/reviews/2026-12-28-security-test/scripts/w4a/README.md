# Scripts of W4-A

Run in the WSL of the stack as root. `chain.sh LOG SCRIPT…` runs scripts one after another, `detach.sh` the same detached; the
`.mjs` probes run in a container of their own (`n` in `lib.sh`). None prints a secret.

| Script | What |
|---|---|
| `auth-away.sh`, `db-away.sh`, `scan-processing.sh`, `proxy-away.sh`, `double.sh`, `cold.sh` | a service away, two away, cold starts |
| `db-writes.sh`, `durable.mjs`, `durable-check.sh` | writes over a crash of PostgreSQL |
| `amqp*`, `forged-pointers.sh`, `resp*` | rights and forged messages at the broker and the backplane |
| `cut.sh`, `cut-late.sh`, `cut.mjs`, `backup-cut.sh` | uploads and a backup cut off |
| `slow.sh`, `slow-2.sh`, `slow.mjs`, `slow-headers.mjs` | gentle exhaustion |
| `egress-1-rules.sh` … `egress-6-new.sh`, `egress-forward.sh`, `reach.mjs` | the firewall |
| `cold-log.sh`, `cores.sh`, `dumps.mjs` | the memory dumps of W4A-02, counts only |
| `audit.sh`, `logscan.sh`, `addresses.sh`, `mail.sh`, `mail-why.sh` | trail, logs, e-mail |
| `after-restart.sh`, `lighter.sh`, `finish.sh`, `rules-end.sh`, `mine.sh`, `stop-mine.sh` | the state of the stack and of what is mine |
