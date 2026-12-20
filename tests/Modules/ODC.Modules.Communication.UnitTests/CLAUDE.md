# CLAUDE.md — ODC.Modules.Communication.UnitTests

The tests of the module Communication: `Chats/`, `News/`, `Tickets/`. The commands, the PostgreSQL databases, the
helpers and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Communication.UnitTests/ODC.Modules.Communication.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Communication.UnitTests -c Lead --no-build
```

## What is tested

- chats (PostgreSQL: reactions, members, renaming, editing, a departure delivered late leaving alone the chats joined
  after it and taking nothing from a person who came back; `ChatConcurrencyTests`: one direct chat per pair, two
  messages cannot take one number — `ChatService.IsNumberTaken` —, a resend lands once);
- tickets (refusals leave no files behind; the list of the handlers: filters, search by number, subject or author, every
  order);
- the index of the news of the whole cabinet read as one row per organization (`GeneralNewsTests`);
- editing and deleting news (`NewsArticleTests`: publishing, the index of the news of the whole cabinet, what goes with
  a deleted article);
- the news discussion, news images (an image the server cannot process in time: `image_busy`, `image_too_complex`).
