# Contributing to ODC

Thank you for improving the cabinet. This guide covers the workflow; the code itself is described in `CLAUDE.md`
(the whole picture, commands, security invariants) and in the `CLAUDE.md` of each project — read the one of the
project you change. User and operator documentation is `README.md` and `docs/` (Ukrainian). Security reports do not go here: see
[`SECURITY.md`](SECURITY.md).

## Prerequisites

- .NET SDK 11.0.100+ (`global.json`), Node.js 24+, pnpm (`corepack enable`), PostgreSQL 14+ (CI uses 18) with an
  account that has `CREATEDB` and `CREATEROLE` for the tests.
- Secrets in the user secrets of `src/ODC.Web` (`ConnectionStrings:Database`, `Seed:DemoPassword`, `Email:*`), never in
  files of the repository. For local runs set `Email:PickupDirectory` so codes land in `.eml` files.

## Workflow

1. Branch from `develop` (`feature/<short-name>`, `fix/<short-name>`); never push to `develop` directly.
2. Keep a pull request small and about one thing: one slice, one fix, one dependency bump. A change that needs many
   steps goes in several pull requests that each build, pass the tests and leave `develop` working. Long-lived branches
   drift from `develop` and hide problems until the merge; merge `develop` into yours often and open the pull request
   early (as a draft).
3. CI (`.github/workflows/ci.yml`) must pass: the Release build with locked restores, the migration drift check, the
   check that the released migrations only grow (`.github/migrations/migration-list-gate.mjs`), the
   unit and integration tests on PostgreSQL with the coverage minimums, the vulnerable package list, the client checks
   and build, CodeQL. Do not lower a coverage minimum or add a CodeQL exception to make a pull request pass without
   saying why in it.
4. Changes to tenancy, identity, signing, encrypted files, CI or the security policy need a review by their code
   owners (`.github/CODEOWNERS`). Everything else needs one approving review.
5. Squash or rebase small fix-ups before the merge; the history of `develop` should read as a list of finished changes.

Repository settings that back this up (administrators): branch protection of `develop` with required status checks,
required reviews and code owner reviews, no force pushes; secret scanning with push protection; private vulnerability
reporting; Dependabot alerts.

## Before you open a pull request

```bash
dotnet build tests/ODC.UnitTests/ODC.UnitTests.csproj -c Release -p:SkipClientBuild=true
dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Release -p:SkipClientBuild=true
dotnet test tests/ODC.UnitTests -c Release --no-build
dotnet test tests/ODC.IntegrationTests -c Release --no-build
cd src/ODC.Client && pnpm typecheck && pnpm lint && pnpm test && pnpm build
```

- Warnings are errors (StyleCop and the .NET analyzers); XML documentation in English on every type and member, JSDoc
  in the client.
- New UI or server texts are Ukrainian with an English translation (`Texts.T` + `src/ODC.Platform/Shared/Localization/en/*.json`;
  Lingui + `pnpm i18n:extract` in the client). `LocalizationTests` and the production client build fail on a missing
  translation.
- A model change comes with its migration (`dotnet ef migrations add …`, one set per context; see `CLAUDE.md`), appended
  to `tests/ODC.UnitTests/Architecture/MigrationList.txt`. Never run `dotnet ef database update`. A merged migration
  is never removed, renamed or reordered; a deliberate squash records the new list's hash, the previous list and the
  upgrade path in `docs/migration-squashes.md`, or CI refuses it.
- A new endpoint: name its permission (`[RequirePermission]` / `[NoPermission]`), keep the antiforgery token for
  state-changing methods, add it to `IsolationMatrixTests` if it takes an identifier, and regenerate the REST API table
  of `docs/API.md` (`ODC_UPDATE_DOCS=1 dotnet test tests/ODC.UnitTests -c Release --no-build -- --filter-class
  ODC.UnitTests.Architecture.ApiReferenceTests`).
- The server is a modular monolith (`docs/ARCHITECTURE.md`): a new dependency between modules is a `ProjectReference` to
  the other module's `Contracts` and a decision (an arrow in `docs/ARCHITECTURE.md`); side effects in other modules go
  through integration events (the outbox). A decision that changes the architecture gets an ADR in `docs/adr/`.
- Update the docs your change makes wrong: `README.md`, `docs/`, the `CLAUDE.md` files, the user manual in the client,
  `docs/threat-model.md` when an asset, an entry point or a trust boundary changes.
- Dependencies: keep them on the newest version once it is three days old; commit `packages.lock.json` and
  `pnpm-lock.yaml`.

## Commits

- An imperative subject (`Add …`, `Fix …`), then a blank line and the details as bullets.
- Use the e-mail address of your GitHub account or its `noreply` address (`git config user.email`); `.mailmap` joins
  older identities.
- Never commit secrets, `appsettings.Production.json`, certificates, keys, `.eml` files, `App_Data/` or IDE folders.
