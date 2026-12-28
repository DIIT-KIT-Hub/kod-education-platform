# Security policy

ODC (Кабінет організаційних документів) handles personal data, organization documents and qualified electronic
signatures. We take reports about its security seriously and thank everyone who reports responsibly.

## Supported versions

There are no releases yet, and nothing is deployed. From the first release on, deployments run a released archive whose
attestation they verified (`docs/DEPLOYMENT.md`), and security fixes come as a new release from `develop`.

| Version | Supported |
| --- | --- |
| `develop` and the latest release | yes |
| older releases, older commits, feature branches | no |

## Updates

How soon a known vulnerability is gone, counted from the day its fix (ours or the vendor's) is available. It covers the
cabinet, its NuGet and npm packages, the .NET runtime, and on the server PostgreSQL, nginx and the operating system.

| Severity where the cabinet uses it (CVSS) | Released or installed within |
| --- | --- |
| critical (9.0+), or exploited already whatever its score | 3 days |
| high (7.0–8.9) | 14 days |
| medium and low | the next release, at most 90 days |

- `.github/workflows/vulnerabilities.yml` compares the locked packages with the advisories every day and fails on a
  finding; CI does the same for every change; Dependabot proposes the update. GitHub starts a schedule only from the
  default branch, so the daily comparison begins to act once that workflow is merged into `develop`; until then it runs
  only when somebody starts it by hand (review R7-D04). The three days a new version waits
  (`minimumReleaseAge`, `cooldown`) are skipped for a security fix — by an exception naming that version, removed
  afterwards.
- A finding that does not affect the cabinet is written down with the reason, in the pull request that ignores it.
- PostgreSQL, nginx and the operating system are the operator's: subscribe to their announcements
  (<https://www.postgresql.org/support/security/>, <https://nginx.org/en/security_advisories.html>). The oldest versions the
  guide allows are in `docs/DEPLOYMENT.md`.
- If something has already happened: [`docs/INCIDENT-RESPONSE.md`](docs/INCIDENT-RESPONSE.md).

## Reporting a vulnerability

- Report privately through GitHub: the repository's **Security** tab → **Report a vulnerability** (private
  vulnerability reporting). Do not open a public issue, pull request or discussion for a vulnerability.
- Describe what is affected (endpoint, page, component), how to reproduce it (requests, a minimal script, the role of
  the account used), what an attacker gains and, if you have one, a suggested fix.
- Use your own accounts and the demo data of a local instance (`Seed:DemoData`). Do not access other people's data,
  do not degrade a running service (no load or denial-of-service tests) and do not use real qualified signature keys of
  other people.
- We acknowledge a report within five working days, keep you informed while we fix it and credit you in the fix's
  advisory unless you prefer otherwise. Please give us 90 days before disclosing it publicly.

**In scope**: the server (the host `src/ODC.Web`, the shared kernel `src/ODC.SharedKernel`, the platform `src/ODC.Platform` and the modules `src/Modules`), the React client (`src/ODC.Client`), the signing worker and relay, the
deployment guidance in `docs/DEPLOYMENT.md`, the CI workflows.

**Out of scope** (report to their vendors): vulnerabilities inside the IIT libraries (`src/ODC.Web/wwwroot/lib/eusign`,
`src/ODC.Web/Native/iit`), PostgreSQL, .NET, Node.js packages — unless the way ODC uses them makes the problem
exploitable; then report it here as well.

## Secrets

- The repository holds no secrets. Development secrets live in the user secrets of `src/ODC.Web`
  (`ConnectionStrings:Database`, `ConnectionStrings:Administration`, `Seed:DemoPassword`, `Email:*`); production settings, the Data Protection certificate
  and the JWT signing key live on the server (systemd's encrypted credentials — `docs/DEPLOYMENT.md` —, environment variables or `appsettings.Production.json`, files outside
  the repository; see `docs/DEPLOYMENT.md`). `.gitignore` excludes `appsettings.Production.json`, `*.pfx`, `*.p12`,
  `*.pem`, `*.key`, `*.eml`, `.env*` and `App_Data/`. The application reads only `appsettings.json`,
  `appsettings.<Environment>.json`, environment variables, the command line and (Development) user secrets: a file such
  as `appsettings.*.local.json` is **not** read, so it is not a place for secrets.
- Nobody hands out passwords: accounts, including the first administrator, are created without one and activated by
  e-mail.
- GitHub **secret scanning** and **push protection** must stay enabled in the repository settings (Settings → Code
  security). A pushed secret is treated as compromised: rotate it first, then remove it from the code.
- Early commits (May 2026) contain the password hash of the seeded administrator of the first prototype and local IDE
  files (`.vs/`, removed since). That account and the seeding of passwords no longer exist, so the hash protects
  nothing; the shared history is not rewritten. Treat that password as burned: never reuse it anywhere.

## How the cabinet is protected

The threat model with the trust boundaries, the threats and their mitigations is in
[`docs/threat-model.md`](docs/threat-model.md); the security features are described in [`docs/SECURITY-DESIGN.md`](docs/SECURITY-DESIGN.md),
[`docs/SIGNING.md`](docs/SIGNING.md) and [`docs/ORGANIZATION-DATABASES.md`](docs/ORGANIZATION-DATABASES.md). Changes to the tenancy, identity and signing code need a
review by their code owners (`.github/CODEOWNERS`) and must keep the security invariants listed in `CLAUDE.md`.
