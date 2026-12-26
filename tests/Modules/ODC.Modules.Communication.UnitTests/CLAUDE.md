# CLAUDE.md — ODC.Modules.Communication.UnitTests

The tests of the module Communication: `Attachments/`, `Chats/`, `News/`, `Tickets/`. The commands, the PostgreSQL databases, the
helpers and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Communication.UnitTests/ODC.Modules.Communication.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Communication.UnitTests -c Lead --no-build
```

## What is tested

- chats (PostgreSQL: reactions, members, renaming, editing, a departure delivered late leaving alone the chats joined
  after it and taking nothing from a person who came back; `ChatConcurrencyTests`: one direct chat per pair, two
  messages cannot take one number — `ChatService.IsNumberTaken` —, a resend lands once; `ChatAudienceTests`: who hears of
  a chat — OBJ-02 —; `ChatFileTests`: the quotas and the files forwarded messages share — RATE-01; `ChatLimitTests`:
  every address that changes a chat has its limit — R4-C04);
- the files of chats and requests (`AttachmentRulesTests`: the accepted types, each with a known signature;
  `AttachmentStoreTests`: a photo is handed over unread and never kept as it came — R4-C01, R3-C05; `AttachmentMalwareTests`: an infected file refused;
  `AttachmentReferenceTests`: the files the platform's sweep must leave);
- tickets (refusals leave no files behind; the list of the handlers: filters, search by number, subject or author, every
  order);
- the cabinet's news (`NewsArticleTests`: who writes them, a reader without any permission or organization, the list,
  publishing, what goes with a deleted article);
- the news discussion, news images (whoever may read the article sees them; an image the server cannot process in time: `image_busy`, `image_too_complex`).
