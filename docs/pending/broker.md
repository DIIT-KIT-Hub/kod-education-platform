# The broker between the processes

RabbitMQ carries two kinds of small messages between the processes of the cabinet: **pointers** to rows of the outbox and
**signals** that wake work. It never carries data: no names, titles, addresses or payloads of events. PostgreSQL stays
the only ledger of what is to be done, of the attempts and of what is dead. Without `Broker:Host` nothing connects, and
the cabinet works as one process, unchanged.

## Objects (virtual host `odc`)

The operator's definitions file declares every durable object. A process only looks for them; a missing one is an error
in the log and a degraded readiness until it exists.

| Object | Kind | What for |
| --- | --- | --- |
| `odc.outbox` | direct exchange | pointers, routing key `deliver` |
| `odc.outbox.deliver` | quorum queue, `x-delivery-limit` 5, dead letters to `odc.dead` | read by every worker |
| `odc.signals` | fanout exchange | signals; not persistent, each lives 30 s |
| `odc.signals.<role>.<random>` | exclusive queue, goes with its connection, at most 1000 messages | a process's own signals; the only object a process declares |
| `odc.dead` | fanout exchange and a queue of at most 10 000 messages | what no worker could read |

A pointer (`type` `odc.outbox.saved`, `message_id` the batch, header `traceparent`):

```json
{ "v": 1, "database": "master", "batch": "<guid>", "messages": ["<guid>"] }
```

`database` is `master` or an organization's identifier; at most 200 messages and 32 KB. A signal (`type` `odc.signal`):

```json
{ "v": 1, "name": "outbox.due", "ids": ["<guid>"] }
```

Signals: `email.queued`, `outbox.due`, `webhook.due`, `creation.queued`, `backup.requested`, `index.due`,
`destruction.due`, `registry.changed`, `access.changed`, `sign-in.ended`. Each is a hint: it only starts a round, or
forgets a cache, that would come by itself. A process ignores what it sent itself and publishes nothing on receiving.

## Accounts and permissions

RabbitMQ asks for *write* on the queue and *read* on the exchange to bind a queue, hence the signals in all three:

| Account | configure | write | read |
| --- | --- | --- | --- |
| `odc_web` | `^odc\.signals\..*$` | `^(odc\.outbox\|odc\.signals(\..*)?)$` | `^odc\.signals(\..*)?$` |
| `odc_worker` | `^odc\.signals\..*$` | `^odc\.signals(\..*)?$` | `^(odc\.outbox\.deliver\|odc\.signals(\..*)?)$` |

(`\|` is a plain `|`; the table needs the escape.) The web account can neither read nor delete pointers, the worker's
cannot write any. A process of the role `All` with `Outbox:Delivery=Broker` needs both sets. No account needs a tag.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Broker:Host` | empty | the broker; empty means none |
| `Broker:Port` | 5671 | 5672 without TLS |
| `Broker:VirtualHost` | `odc` | |
| `Broker:UserName`, `Broker:Password` | empty | required with a host; the password is a secret |
| `Broker:UseTls` | `true` | |
| `Broker:CertificateAuthorityPath` | empty | PEM of the authority; empty means those the system trusts |
| `Outbox:Delivery` | `Inline` | `Broker`: requests send pointers and the workers deliver |

The start refuses: a host without an account; `UseTls=false` to another machine outside Development; an authority file
that cannot be read; `Outbox:Delivery=Broker` without `Broker:Host`.

## Delivery

With `Outbox:Delivery=Broker` a request saves its change with the outbox rows as always, leaves a pointer in memory and
answers. The pointer is published with the broker's confirmation. A worker takes the lock the sweep takes, reads the rows
from the database and runs the same handlers with the same inbox, order (`goes_first`), attempts and audit. What a
reaction raises itself is delivered at once where the reaction runs.

A worker trusts nothing in a pointer: it delivers only rows that exist, wait and are not paused after a failure. A forged
pointer can at most make it deliver what it would deliver anyway.

## When something fails

| Failure | What happens |
| --- | --- |
| The broker is down, refuses or is slow | Requests go on. Pointers are dropped, never kept; the worker's sweep delivers the rows after their grace of a minute (a sweep runs once a minute, so within about two). No delivery attempt is counted. `/health/ready` is degraded |
| The process stops before it published | The same: the sweep |
| A worker stops in the middle | The pointer is not acknowledged and comes again; handlers that finished do not run again |
| A handler fails | An attempt of the row, with its growing pause; the pointer is acknowledged |
| The database is busy or down | The pointer is acknowledged, the row waits for the sweep |
| No worker runs | Pointers wait in the queue and rows in the database; nothing is delivered |
| Signals are lost | Work starts at its next round; caches live up to a minute, live connections of an ended sign-in up to 30 s |

A connection is made again after 1 s, then after pauses that double up to 30 s.

## What the operator sees

- `/health/ready`: the check `broker` is degraded while the process is not connected, or a pointer was lost within the last
  minute.
- Metrics: `odc.broker.published` (pointers and signals: published, dropped, failed), `odc.broker.consumed` (delivered,
  nothing, unavailable, put_off, failed, unreadable), `odc.broker.signals` (by name).
- `outbox dead`, `outbox retry` and `outbox discard` work as before, on the database. Commands do not connect to the
  broker: what `retry` makes due, the worker's sweep delivers within about a minute.
- **The queue `odc.dead` is not the list of dead events.** It holds messages that are no pointers, and pointers that came
  back more than five times (workers that kept dying). The rows they name are still in the database and the sweep delivers
  them, so nothing is moved back from it: find out who sent the message or why the workers stopped, then purge it.

## Tests

`RealBrokerTests` need `ODC_TEST_BROKER`, the AMQP address of a virtual host for the tests alone (they delete the
cabinet's objects in it and refuse the virtual host `odc`), with an account that may do everything there. Without it they
skip, and **fail on the build server** (`CI=true`): the server job needs a RabbitMQ service before they reach it.
