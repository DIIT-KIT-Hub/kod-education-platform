# Stream S11 - Supply chain, build and release, deployment files and the operator's side

Authorized test of the owner's own system, 2026-12-28. Status: finished.

## Result

No Critical, High or Medium finding. Five Low findings and a list of Info notes. The CI, the release pipeline, the pinning
of images and of the signing library, the operator commands and the backup format held against everything tried or read.

| Id | Severity | Finding | Proof |
|---|---|---|---|
| S11-01 | Low | A container reaches the Docker host through the bridges the egress script does not cover | live for the path; the state after `apply` read from the script |
| S11-02 | Low | `web` and `auth` can delete or replace every backup and the copies of the audit chain's checkpoints | live (`test -w`) |
| S11-03 | Low | The stack is built on the server from a pulled branch: no attested artifact, and system packages can stay old unnoticed | read |
| S11-04 | Low | A production start says nothing about demo accounts that share one password | live |
| S11-05 | Low | `Email:PickupDirectory` in Production writes activation codes to disk without refusal or warning | read, and the mode of the folder live |

## Scope and method

Read: `.github/`, `deploy/`, both Dockerfiles, `tools/`, the operator commands, backup and restore code, the settings
validation, `docs/STACK.md`, `docs/DEPLOYMENT.md`, the whole git history. Live: `docker inspect`, `docker history`,
`docker compose exec` with reading commands, read-only SQL for counts. No build, no test suite, nothing restarted.
Advisories were looked up by the public names of components only. Scripts: `../scripts/s11/`.

CVSS 4.0 vectors below are my own judgement; I did not calculate their numeric scores.

## Coverage

| # | Block | What was checked | Verdict |
|---|---|---|---|
| 1 | CI | triggers, permissions, actions, `run:` interpolation, caches, the samples' key, gates, CodeQL exceptions | holds |
| 2 | Release | separation of build and publishing, attestation, gate | holds; depends on settings of GitHub (below) |
| 3 | Dependencies | vulnerable NuGet packages of both solutions, sources, locks, the IIT library | holds; no vulnerable package listed |
| 4 | Images | running digests, history, contents, versions | holds; S11-03 |
| 5 | Compose and setup scripts | state modes, secrets, networks, firewall script | S11-01, S11-02 |
| 6 | systemd, nginx, `odc-command` | read whole | holds |
| 7 | Operator commands | parsing, root refusal, confirmation, handling of secrets | holds |
| 8 | Backups and restore | seals, archive names, temporary folders, pruning | format holds; S11-02 for the place |
| 9 | Secrets in the repository | HEAD and 1120 commits | no live secret found; one old local password (Info) |
| 10 | Guides against reality | STACK.md, DEPLOYMENT.md against code and stack | S11-01, S11-04, S11-05 |
| 11 | `tools/` | DemoData, SigningSamples, IitProvenance, SampleSigner | holds; S11-04 |

### What held, in detail

- **CI.** Only push, pull request, manual and scheduled triggers. Read-only token by default. Every action pinned by commit,
  `persist-credentials: false`, no package cache, no `${{ }}` inside `run:`. The samples' key is in one step behind an
  environment, in a job that builds nothing, and the job fails if the key reaches an untrusted run. `workflow-rules.mjs`
  enforces this. The three accepted CodeQL findings still match the present source lines.
- **Release.** The build job can only read. The publishing job runs no package of the repository, compares the digest,
  attests the archive and its SBOM and verifies the attestation. The gate wants `vX.Y.Z`, an ancestor of `develop` and a
  successful CI run of the commit.
- **IIT library.** 5 of 5 browser files, 13 of 13 Linux and 14 of 14 Windows modules equal the manifest. Only the documented
  empty `linux-x64/ospus.ini` is outside it.
- **Images.** Every third-party container runs exactly the digest of `compose.yaml`. The history of both built images holds no
  line with "password", "secret" or "token". The final web image has no sources, SDK or key files; `/app` belongs to root, the process does not.
- **State.** Every key and password the setup made is 0400 with its consumer's uid. No secret is in an environment variable.
- **Operator commands.** Unknown forms exit 2; destructive ones need `--yes`; organization codes are looked up in the
  registry and never become a path; PostgreSQL's tools get arguments as a list and the password outside the command line.
- **Backups.** The manifest's seal or signature is verified before anything is used, the dump is bound to the backup's
  identifier, names in the archive are checked, and the dump is restored as the powerless owner.
- **Secrets.** No private key, provider token or key-like file in HEAD or in any commit. Token shapes in HEAD are test values.

## Findings

### S11-01 (Low) - Containers reach the host past the egress script

CVSS:4.0/AV:A/AC:L/AT:P/PR:H/UI:N/VC:N/VI:N/VA:N/SC:L/SI:L/SA:L

**Where:** `deploy/stack/stack-egress.sh:80` and `:92-96`; the promise in its lines 16-17 and in `docs/STACK.md`.

**What:** the script rejects connections to the machine itself only from the five `egress-*` bridges. The internal networks
(`proc`, `scan`, `bus`, `live`, `auth-link`) and `edge` have no such rule. Docker's `internal` stops routing outwards, not
connections to the bridge's own address on the host.

**Proof:** `host-reach.sh` connected from `processing`, `web`, `auth`, `worker`, `clamd` and `rabbitmq` to the gateway address
of each of their networks, on a closed port. In 19 of 19 cases the answer was "refused", so the packet reached the host's
TCP stack. **Limits:** the egress rules are not applied on this machine (stream S4, F1), so "still open after `apply`" comes
from reading the rules. On this host nothing useful listens there: the site is bound to the loopback.

**Effect:** whoever takes over the parser of strangers' files (`processing`, `clamd`) can reach SSH, a database or an
administration port that the server binds to all addresses.

**Fix:** in the `INPUT` chain, reject new connections from every bridge of the project, and give `edge` a rule in `DOCKER-USER`.
Correct the guide until then.

### S11-02 (Low) - The processes that face the network can destroy the backups

CVSS:4.0/AV:N/AC:L/AT:P/PR:H/UI:N/VC:N/VI:L/VA:H/SC:N/SI:N/SA:N

**Where:** `deploy/stack/compose.yaml:256,326,407` (`odc-backups` mounted read-write into `auth`, `web` and `worker`).

**Proof:** `backups-writable.sh`: `/var/backups/odc`, `audit` and `audit/chain` are writable in all three containers. Nothing was written.

**Effect:** code running in `web` or `auth` can delete all local backups and the anchors under `audit/chain`. The guide says
those anchors prove that nobody rewrote the trail; from these processes they can be removed, and such a process also holds the
Data Protection key (S4's accepted residual). The guide's advice to copy the volume off the machine limits the damage, but
nothing enforces or checks that copy.

**Fix:** mount the volume into `worker` and `migrate` only and move what `web` and `auth` write there to the worker. The
code of the anchors and of the audit archives also uses this folder, so that needs a change first. Until then, make the copy
off the machine append-only and a required step of the guide.

### S11-03 (Low) - The stack's updates have no verified origin and can keep old system packages

CVSS:4.0/AV:N/AC:H/AT:P/PR:H/UI:P/VC:H/VI:H/VA:H/SC:N/SI:N/SA:N

**Where:** `docs/STACK.md:37,147,210`; `deploy/container/Dockerfile:56`; `services/processing/Dockerfile:39`;
`.github/workflows/vulnerabilities.yml`.

**What:**
1. The systemd way installs only an archive whose attestation was verified (`docs/DEPLOYMENT.md`, "Публікація"). The stack
   is updated by `git pull` and `docker compose build`, so it runs whatever the branch holds at that moment, without the
   release gate, the owner's approval or an attestation.
2. LibreOffice, Poppler, Tesseract, OpenSSL and `pg_dump` come from `apt-get install` without versions, in a layer above a pinned
   base. The guide's plain `docker compose build` reuses that layer from Docker's cache while the base digest and the
   instruction are unchanged. The daily check lists NuGet packages of both solutions, never the system packages of the images.
   A fixed parser may therefore not arrive, and nobody is told.

**Proof:** read. `layer-dates.sh` shows that the packages here are fresh (installed 2026-12-27), so this is no present exposure.
The reuse of the layer is Docker's documented behaviour; I did not run a build to show it.

**Fix:** build the stack from a verified release (a tag whose attestation was checked, or images published and attested by the
release workflow). Document `docker compose build --pull --no-cache` for updates. Scan the images' system packages on a schedule.

### S11-04 (Low) - Demo accounts in a production cabinet go unnoticed

CVSS:4.0/AV:N/AC:L/AT:P/PR:N/UI:N/VC:H/VI:H/VA:H/SC:N/SI:N/SA:N (only where such accounts were left in a cabinet used for real)

**Where:** `tools/DemoData/README.md` (the way to create them), `DemoPopulation.cs:18`; the start refuses only the setting
`Seed:DemoData`.

**Proof:** the stack runs as `Production` with 135 accounts of the demo domain. 132 are active and have a password, the
system administrator among them; **one of the 132 has no authenticator**. The start logged no warning about them. The
password itself was neither read nor tried.

**Effect:** demo accounts share one password. Whoever knows it can enrol their own authenticator on an account without one,
since the first enrolment asks for the password alone. For the others the second factor still protects. On this test machine that
is intended; the risk is a trial cabinet that becomes the real one.

**Fix:** at a start outside Development, count accounts of the demo domain, log a critical line and degrade the readiness. Give the
tool a command that blocks them all. Say in its README that such a cabinet must never be used for real.

### S11-05 (Low) - The mail folder is accepted silently in Production

CVSS:4.0/AV:L/AC:L/AT:P/PR:H/UI:N/VC:L/VI:L/VA:N/SC:N/SI:N/SA:N

**Where:** `src/ODC.Web/Hosting/SettingsValidation.cs:172` (the folder only switches the TLS rule off),
`SmtpEmailSender.cs:605`, `deploy/stack/compose.yaml:74` (`ODC_MAIL_FOLDER`).

**What:** with `Email:PickupDirectory` set, letters with activation codes are left as readable files and never reach people.
The guide says never to do it on a server people use, but the start neither refuses nor warns.

**Proof:** read. On this stack, where the folder is set on purpose, it is `0755` inside the container and belongs to the
service's account. No letter was opened.

**Fix:** warn at every start outside Development and degrade the readiness; create the folder as `0700`.

## Info

- `stack-egress.sh`: `remove`, then a failure under `set -e` before the last two lines, leaves no rule in force. Build the new chain first, then swap.
- CODEOWNERS has no entry for `nuget.config`, `dotnet-tools.json`, the client's
  package files and Vite configuration, `src/ODC.Web/Hosting/` or `.dockerignore`. With one maintainer the effect is small.
- Dependabot's NuGet entry names only `/`, not `services/processing`. The daily advisory check does cover that solution.
- The ClamAV sample in `docs/DEPLOYMENT.md` uses the mutable tag `clamav/clamav:1.5_base`; the stack pins a digest.
- A mistyped `--option` after an operator command is taken for a setting and not reported.
- Pruning of scheduled backups trusts the date in a manifest whose seal it does not check; whoever can write there can delete anyway.
- The web image carries `appsettings.Development.json`, 18 `.pdb` files and libvips for other platforms. None is used in Production.
- An old `appsettings.json` in the history (commits `eca07441` to `5cc7fd6c`) holds a password of a local database. Make sure it is used nowhere.
- `.gitignore` does not name `*.dump` or `src/ODC.Client/e2e/.auth`.
- `tools/SampleSigner` has no lock file. It is not shipped.
- The internal certificates end on 2028-01-27; the guide says only those between `web` and `auth` are watched.

## Suspicions, not proven

- **A tag with its own workflow.** A pushed `v*` tag runs the `release.yml` of the tagged commit. Someone with write access
  could tag a commit whose workflow has no gate and no environment, and its attestation would still satisfy the documented
  `gh attestation verify` command. Only GitHub's settings stop this. Checking on the server that the source commit is on `develop` would close it.
- **The samples job** gives up sudo, Docker and `ptrace`, but tests of the same user might still influence the runner's
  process in another way. That can only be tried on GitHub's runner.

## Versions and advisories checked

"Fixed" means that the source names the running version, or an older one, as containing the fix.

| Component | Running | Found | Applies? |
|---|---|---|---|
| nginx | 1.30.9 | six CVEs of December 2026, among them CVE-2026-141128 and CVE-2026-141133, fixed in 1.30.9 (secondary source) | no |
| RabbitMQ | 4.4.2 | the ten newest advisories on the vendor's page are fixed in 4.4.2 (10 of 195 shown) | no |
| Erlang/OTP | 29.2 | CVE-2026-128875, CVE-2026-129343 and others fixed in 29.2; for CVE-2026-133565 the CVE record names no fixed version, the vendor's patch page 29.2 | no, by the vendor's page |
| Valkey | 9.2.2 | eight CVEs (CVE-2026-125939 to -125941, -125943 to -125947) fixed in 9.2.2, the newest release | no |
| ClamAV | 1.5.5 | ten CVEs, among them CVE-2026-76421, affect up to 1.5.4 | no |
| .NET, ASP.NET Core | 11.0.1 | December 2026 bulletin, CVE-2026-136581 and CVE-2026-136572 among others, fixed in 11.0.1 | no |
| PostgreSQL, `pg_dump` | 19.0 | no advisory found; the vendor's table for 19 came back empty | inconclusive, nothing known |
| LibreOffice | 26.2.7.3 | 19 vulnerabilities published in November 2026, fixed in 26.2.7 (press report) | no |
| Poppler | 26.01.0-2ubuntu0.3 | USN-8400-1 (CVE-2026-10118, fixed in 0.1), USN-8950-1 (fixed in 0.3) | no |
| Tesseract | 5.5.0-1build1 | **affected version**: CVE-2026-73066, -73067, -88047 to -88054, -119338 to -119341, fixed upstream in 5.5.3 or 5.5.4. Ubuntu's fix for CVE-2026-88049 is 5.5.0-1ubuntu0.1~esm1, only through Ubuntu Pro | not reachable as used, see below |
| Leptonica | 1.86.0-1 | **affected version**: CVE-2026-137063 (input over 1,000,000,000 bytes; Ubuntu 26.04 "vulnerable"). CVE-2026-112213 (JPEG 2000 with uneven components; affected versions not stated) | not reachable as used, see below |
| libvips | 8.18.8 | CVE-2026-33328, -35591, -69242, -70651, -70654 fixed in 8.18.1 to 8.18.3; USN-8755-1 names no upstream version | no for the five; USN-8755-1 not determined |
| NuGet, both solutions | locked versions | `dotnet package list --vulnerable --include-transitive`: none | no |

**Tesseract and Leptonica.** The Tesseract flaws whose descriptions I read need a crafted language model, a crafted adapted
template or PAGE XML output. The service uses the distribution's models, which root owns, and writes plain text
(`ScanRecognizer.cs`, the arguments of the recognition). Leptonica gets only a PNG that libvips or Poppler wrote with a limited
size, never a stranger's JPEG 2000. So this is no finding, but the packages should be followed: Ubuntu's standard updates did
not bring the fix.

**Sources:** [RabbitMQ](https://www.rabbitmq.com/security.html),
[Valkey](https://github.com/valkey-io/valkey/releases),
[OTP 29.2](https://elixirforum.com/t/patch-package-otp-29-2-released/77712), [its CVEs](https://www.issoh.co.jp/md/tech/21465),
[nginx](https://www.linuxcompatible.org/story/nginx-releases-13111-and-1309-to-patch-six-cves-in-december-2026-security-update/),
[ClamAV](https://blog.clamav.net/2026/), [its CVEs](https://cybersecuritynews.com/clamav-patches-10-high-severity-vulnerabilities/),
[.NET](https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-december-2026-servicing-updates/),
[PostgreSQL 19](https://www.postgresql.org/support/security/19/),
[LibreOffice](https://forest.watch.impress.co.jp/docs/news/2156916.html),
[Poppler USN-8400-1](https://ubuntu.com/security/notices/USN-8400-1), [USN-8950-1](https://osv.dev/vulnerability/USN-8950-1),
[Tesseract](https://security-tracker.debian.org/tracker/source-package/tesseract), [CVE-2026-88049](https://ubuntu.com/security/CVE-2026-88049),
[Leptonica CVE-2026-137063](https://ubuntu.com/security/CVE-2026-137063), [CVE-2026-112213](https://security-tracker.debian.org/tracker/CVE-2026-112213),
[libvips USN-8755-1](https://ubuntu.com/security/notices/USN-8755-1).

## Settings the owner must verify

1. A tag ruleset: only the owner creates `v*` tags, and nobody moves or deletes them. Immutable releases on.
2. The environment `release` asks for the owner's approval and admits only `v*` tags.
3. The environment `signing-samples` admits only the protected branches, and no repository secret has the name of its key.
4. Protection of `develop` and `KOD/full-refactoring` with the required checks and no bypass.
5. Secret scanning with push protection, Dependabot alerts, and approval for workflow runs of outside contributors.

## Not tested

- The egress rules after `apply`: applying them would change the host.
- A live restore, and pruning: they would change the stack. The code was read.
- A rebuild with a stale layer, and CI and release runs on GitHub: outside this stream's limits.
- `tools/IitProvenance/verify.mjs`: read, not run (it downloads about 70 MB from the vendor).
- Vulnerable client packages: another stream's.
- Advisories one by one for Docker Engine 29.10.2, the kernel, OpenSSL, curl, libxml2, libexpat, libtiff, the other system
  libraries, OpenSearch and Fluent Bit (neither runs here).
- `docs/INCIDENT-RESPONSE.md`, `docs/ORGANIZATION-DATABASES.md` and most of `docs/threat-model.md` were not compared with the code.

## Nothing left changed

Only this file and `../scripts/s11/` were written. No service, setting, database row, firewall rule or file of the stack was
changed, no account was signed in to, no listener was opened and no container was started or stopped.
