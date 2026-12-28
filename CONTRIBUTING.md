# Contributing to ODC

Thank you for improving the cabinet. This guide covers the workflow; the code itself is described in `CLAUDE.md`
(the whole picture, commands, security invariants) and in the `CLAUDE.md` of each project — read the one of the
project you change. User and operator documentation is `README.md` and `docs/` (Ukrainian). Security reports do not go here: see
[`SECURITY.md`](SECURITY.md).

## Prerequisites

- .NET SDK 11.0.101+ (`global.json`: the newest installed 11.0.1xx is picked) with the runtime **11.0.1 or newer** (the security
  bulletin's fixes: a host outside Development refuses an older runtime, `Hosting/RuntimeVersion`, and CI fails on
  one), Node.js 24+, pnpm (`corepack enable`), PostgreSQL 19 with the latest fixes (`docs/DEPLOYMENT.md`; an older major release is refused) with
  an account that has `CREATEDB` and `CREATEROLE` (never `SUPERUSER`) for the tests.
- Secrets in the user secrets of `src/ODC.Web` (`ConnectionStrings:Database`, `ConnectionStrings:Administration`,
  `Seed:DemoPassword`, `Email:*`), never in files of the repository. For local runs set `Email:PickupDirectory` so
  codes land in `.eml` files. The local accounts are those of production (`docs/DEVELOPMENT.md`).

## Workflow

1. Branch from `develop` (`feature/<short-name>`, `fix/<short-name>`); never push to `develop` directly.
2. Keep a pull request small and about one thing: one slice, one fix, one dependency bump. A change that needs many
   steps goes in several pull requests that each build, pass the tests and leave `develop` working. Long-lived branches
   drift from `develop` and hide problems until the merge; merge `develop` into yours often and open the pull request
   early (as a draft).
3. CI (`.github/workflows/ci.yml`) must pass: the Release build with locked restores, the migration drift check, the
   check that the released migrations only grow and keep their files byte for byte (`.github/migrations/migration-list-gate.mjs`,
   which also refuses `#line`, interceptors and the like in the server's sources, with the self-tests of the CI gates), the runtime check, the
   unit and integration tests on PostgreSQL with the coverage minimums, the vulnerable package list, the client checks
   and build, the end-to-end tests, the samples of `deploy/` (nginx, systemd), CodeQL. A change of the IIT library's files (`src/ODC.Web/Native/iit/**`,
   `src/ODC.Web/wwwroot/lib/eusign/**`) or of `tools/IitProvenance` also runs `.github/workflows/iit-provenance.yml`
   (`node tools/IitProvenance/verify.mjs`: the browser files rebuilt from the ID.GOV.UA sources, the native modules
   compared with IIT's archive; reviews R7-W06, R7-Z02), and the pull request quotes its result (`.github/pull_request_template.md`). Do not lower a coverage minimum or add a CodeQL exception to make a pull request pass without
   saying why in it; an exception names one finding — rule, file, line and the text of the line
   (`.github/codeql/accepted.json`, format in `.github/codeql/codeql-gate.mjs`) — and the gate prints the entry to paste.
4. Changes to tenancy, identity, signing, encrypted files, CI or the security policy need a review by their code
   owners (`.github/CODEOWNERS`). Everything else needs one approving review. While one person writes and owns the
   code, GitHub cannot require either (an author never approves their own pull request: "Repository settings" below),
   so the pull request, the required checks and the gates are what holds, and the code is reviewed by the external
   rounds recorded in `docs/reviews/`; the rule applies as written from the moment a second reviewer joins.
5. Squash or rebase small fix-ups before the merge; the history of `develop` should read as a list of finished changes.
6. **Packages of a review round** (reviews R7-X05, R7-Z04, R7-A03). The fixes of an external review may be worked on as
   several packages, a branch each, merged one after another into the **integration branch** (`KOD/full-refactoring`
   until it is merged into `develop`, then `develop`). The aim: a red run names the package that caused it, and no
   change reaches the branch without its tests having run. So:
   - **Before the merge** the package's own tests pass on its branch: the classes it adds or changes and those that cover
     what it touches, and the build without warnings. What could not run there (a workflow, another operating system, a
     real key) is named in the merge commit.
   - **One merge, one pull request, one run.** A package is merged through a pull request (the branch is protected: below)
     whose checks passed on the branch brought up to date; the next package is merged only once the run of the merge
     itself has ended. Several merges are never pushed together: CI judges only the last one, and none of those before
     it was ever seen green or red by itself.
   - **A red run stops the merges.** Its cause is found first. One that is the package's, or appears only beside another
     package (a test that held a string the other one changed), is fixed on the package's own branch — brought up to
     date with the integration branch — and merged again as a pull request of its own; nothing is committed on the
     integration branch directly, a one-line fix of a test neither. A test that fails now and then is a fault like any
     other: the run is not simply started again until it is green.
   - **A red run with one known cause that no code can repair** (a setting only the owner can change: the samples' key
     missing from the environment `signing-samples`) stops nothing as long as **every other step** of that run is green;
     the status document names the run and the cause. Anything else red beside it counts as a red run.
   - **What no finding asked for** — an idea met on the way, a clean-up — is a branch and a pull request of its own, after
     the round's packages or before them, not a commit between them.
   - **The round's status document** (`docs/reviews/`) is written last. It says for every finding what was done and in
     which commit, names every run of the round that was red and why, says where this order was not kept, and refers to
     the reviewers' reports instead of retelling them. It claims no test, run or order that the history does not show.

## Repository settings

CI only judges; what makes its verdict binding are settings of the repository on GitHub, which the owner applies (they
are not part of any file here). Each of them closes a gap a review found (round 5: R5-V01, R7-V01, R7-Q01, R7-Q06):

1. **Branch protection** (Settings → Branches → Add rule, or Settings → Rules → Rulesets targeting the branches) of
   `develop` **and** `KOD/full-refactoring`:
   - *Require a pull request before merging*. **With two or more people who can review**: 1 approval, *Dismiss stale
     pull request approvals when new commits are pushed*, *Require review from Code Owners*, *Require approval of the
     most recent reviewable push*. **While one person writes and owns the code** (review R7-W05: GitHub never lets an
     author approve their own pull request, so with those four rules and no bypass nothing could ever be merged):
     *Required approvals* 0 and the three review rules off — the pull request, the required checks below and the
     rules against force pushes and deletions still hold, and the reviews of the code are the external rounds
     recorded in `docs/reviews/`. Turn the four rules on as soon as a second reviewer joins (and name them in
     `.github/CODEOWNERS`);
   - *Require status checks to pass before merging* and *Require branches to be up to date before merging*, with these
     required checks (the jobs' names, as GitHub shows them):
     - `Released migrations (a transition the base allows) and the gates' self-tests`
     - `Server (build, migrations, unit and integration tests, vulnerable packages)`
     - `Client (typecheck, lint, tests, build, audit)`
     - `End-to-end (Playwright on the built client and a running server)`
     - `CodeQL (csharp)`
     - `CodeQL (javascript-typescript)`
     - `CodeQL (actions)`
     - `Real signing samples (runs of the protected branches)`
     - `Deployment samples (nginx, systemd)`
   - *Do not allow bypassing the above settings* (administrators included), *Block force pushes*, *Restrict deletions*;
     no direct pushes (a ruleset: *Restrict updates* except through pull requests).
   A push to these branches still runs the whole workflow and is never cancelled by a newer one, so every transition of
   the branch is judged (the migration gate compares each push with the branch as it was).
   **This comes first, before the secret of setting 2** (review round 10): the environment trusts whatever these branches
   hold, so while anyone can push to `KOD/full-refactoring` directly, a changed `ci.yml` pushed there gets the key with no
   check having seen it.
2. **Environment `signing-samples`** (Settings → Environments; it exists already: GitHub created it, without any rule,
   the first time a run named it). After setting 1, in this order: **first** its deployment branches, `develop` and
   `KOD/full-refactoring` only — mandatory before the secret: without it a pull request whose changed workflow names the
   environment gets the key, and no check of CI notices —, optionally the key's owner as a required reviewer, and only
   **then** the secret `SIGNING_SAMPLES_KEY`, there and **nowhere else** (delete a repository or organization secret of
   that name: CI fails every pull request while one exists). So a pull request never checks the real samples: that is a
   decision (review R7-W05), and only the run of the protected branch after the merge does — a change that breaks them
   is merged green and turns the branch red, and is then fixed or reverted first. Step by step:
   `docs/signing-samples.md`, section 8.
3. **Actions** (Settings → Actions → General): *Require approval for all outside collaborators* for workflows of pull
   requests from forks; workflow permissions *Read repository contents* (the workflow asks for nothing more).
4. **Security** (Settings → Code security): secret scanning with push protection, private vulnerability reporting,
   Dependabot alerts.
5. **Release tags** (Settings → Rules → Rulesets → New tag ruleset, target `v*`; review R7-X02): *Restrict creations*
   (only the owner, through the bypass list), *Restrict updates*, *Restrict deletions*, no bypass otherwise. A release
   tag that could be moved or deleted would let the migration gate allow a squash after the release (below).
6. **Environment `release`** (Settings → Environments → New environment, **before the first tag**; audit OPS-01): *Required
   reviewers* — the owner —, *Deployment branches and tags* → *Selected* → the tag pattern `v*` only. The job that signs and
   publishes a release waits for that approval. Without this setting GitHub creates the environment itself with no
   rule, and a tag publishes at once.
7. **Immutable releases** (Settings → General → Releases → *Enable release immutability*): the files and the tag of a
   published release cannot be replaced.

## Releases

A **release** is a git tag `v<major>.<minor>.<patch>` (the pattern `v*`, e.g. `v1.0.0`) on a commit of `develop`,
created and pushed by the owner (`git tag -a v1.0.0 -m "…" <commit> && git push origin v1.0.0`). The tag starts
`.github/workflows/release.yml` (audit OPS-01): it refuses a commit that is not on `develop` or whose CI run on `develop`
did not succeed (`.github/release/release-gate.mjs`; a run started by hand judges the head of the branch at that moment,
so for an older commit run its own failed run again, or put the tag on the head: review R7-C07), builds the archive with
locked packages in a job without any right to
write, and in another job, after the owner's approval (setting 6), attests the archive's origin and its SBOM
(`.github/release/sbom.mjs`), compares the commit the tag names by then with the one the gate judged and the build
packed, and refuses a tag moved meanwhile, checks the attestation the way an operator does and publishes the release. Nobody uploads a
file to a release by hand, and only that archive is deployed (`docs/DEPLOYMENT.md`, «Публікація»). Tags `v*` mean nothing else: never tag anything but a release
with them, and never move or delete one (setting 5 above).

The first release ends the time when migrations may be squashed (review R7-X02): databases and backups of a release
carry its migrations' identifiers, and a squash would leave them unable to migrate or restore (`docs/DEPLOYMENT.md`,
"Оновлення й повернення до попередньої версії"). The migration gate therefore refuses, recorded in
`docs/migration-squashes.md` or not, every transition that removes, renames, reorders or edits a migration of the base
once the base holds a release — once `git tag --merged <base> --list "v*"` names a tag; from then on a change of the
schema is always a new migration appended to the list. Before the first release a squash stays the owner's recorded
decision (`docs/migration-squashes.md`).

## Before you open a pull request

```bash
dotnet build tests/UnitTests.slnf -c Release -p:SkipClientBuild=true
dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Release -p:SkipClientBuild=true
dotnet test --solution tests/UnitTests.slnf -c Release --no-build --max-parallel-test-modules 1
dotnet test tests/ODC.IntegrationTests -c Release --no-build
cd src/ODC.Client && pnpm typecheck && pnpm lint && pnpm test && pnpm build
```

- Warnings are errors (StyleCop, Meziantou, Sonar, Roslynator and the .NET analyzers, configured in `.editorconfig`); XML documentation in English on every type and member, JSDoc
  in the client.
- New UI or server texts are Ukrainian with an English translation (`Texts.T` + `src/ODC.Platform/Shared/Localization/en/*.json`;
  Lingui + `pnpm i18n:extract` in the client). `LocalizationTests` and the production client build fail on a missing
  translation.
- A model change comes with its migration (`dotnet ef migrations add …`, one set per context; see `CLAUDE.md`), appended
  to `tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt` and, as the fingerprint of what it does, to
  `MigrationOperations.txt` beside it (`ODC_UPDATE_MIGRATION_LIST=1` on `MigrationListTests` and
  `MigrationOperationsTests`; review R7-B01). Never run `dotnet ef database update`. A merged migration
  is never removed, renamed, reordered or edited (its `.cs` and `.Designer.cs` stay byte for byte), and the migrations
  folder holds nothing but the two files of every listed migration and the two model snapshots — and the compiled
  assembly agrees: every method of a migration comes from its two files and of a snapshot from its file, read from
  ODC.Web's PDB by `MigrationAssemblyTests` (review R7-Y02: a third part of the partial class elsewhere), and no source
  of the server holds a directive that could name another file there (`#line`, `#pragma checksum`: review R7-Z01,
  `CompiledSourceTests` and the gate) or an interceptor (`InterceptsLocation`, which replaces a call of a migration from
  any other file: review R7-A01; `MigrationAssemblyTests` also reads what the compiled migrations call); a deliberate squash
  (only before the first release: "Releases" above) records its transition — the hash of the previous list → the hash
  of the new one, as the gate prints them —, the previous list and the upgrade path in `docs/migration-squashes.md`,
  or CI refuses it.
- A new endpoint (`<UseCase>Endpoint` in its use case, listed in the feature's group): name its permission (`RequirePermission` on the
  endpoint or the group, `[RequirePermission]` / `[NoPermission]` on the request), keep the antiforgery token for
  state-changing methods, add it to `IsolationMatrixTests` if it takes an identifier, and regenerate the REST API table
  of `docs/API.md` (`ODC_UPDATE_DOCS=1 dotnet test tests/ODC.ArchitectureTests -c Release --no-build -- --filter-class
  ODC.ArchitectureTests.Api.ApiReferenceTests`).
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
- Never commit secrets, `appsettings.Production.json`, certificates, keys (a person's qualified key above all:
  `Key-6.dat`, `.jks`, `.pk8`, `.zs2`; `.gitignore` knows them, a renamed one it does not), `.eml` files, `App_Data/` or IDE folders.
