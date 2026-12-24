# CLAUDE.md — ODC.Modules.Notifications.UnitTests

The tests of the module Notifications. The commands, the PostgreSQL databases, the helpers and the rules every test
project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Notifications.UnitTests/ODC.Modules.Notifications.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Notifications.UnitTests -c Lead --no-build
```

## What is tested

- notifications: replies, chat messages collected, read and deleted by their recipient, a second delivery of one outbox
  message notifying nobody twice (two deliveries at the same moment too: the unique index);
- only members and admitted guests told of an organization, anybody of the platform's requests and news; the discussion opened reads the notifications
  about its article;
- the retention of read and unread notifications and its settings, its first round at the start (review R4-Q07).
- the delivery outside the cabinet (`Delivery/`, on `DeliveryCabinet`: a still clock at noon in Kyiv): the category of every
  kind and the defaults, the immediate e-mails (who gets one, folding, the limits, a delivery repeated after a crash), the
  digest (its hour, one a day, another server's claim), the settings, the unsubscribe tokens and an erased account.
