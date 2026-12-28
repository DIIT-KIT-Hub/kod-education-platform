# Standards conformance: operations, infrastructure, signatures and law

28 December 2026. One stream of the authorized security test; it only read. **Nothing was run against
the stack by this stream**: no request, container, build or test. What is called live was proven by the other streams.

## How to read this

The system is at the stage of a first version and runs on one machine; it is not in production. So each verdict is about the *product and
its guides*; what an organization must do at deployment is named apart.

| Verdict | Meaning |
|---|---|
| Met | The product does it, or its guides lead to it without a gap known to me |
| Partly | A part is missing or unproven |
| Not met | Missing |
| Operator's duty | Only the organization that runs the cabinet can do it; the product may help |
| Not applicable | The subject does not exist here |

- **Evidence.** "Live (sN)" means proven on the running stack by that stream (`streams/sN-….md`). **A row without that word is by reading** of
  code, tests and guides. A test class named as evidence exists; I did not run it.
- **Remedy.** `R1`, `R2` … point to the list in section 11, ordered by importance, with sizes: small (up to a day or two), medium (up to two
  weeks), large (more).
- **Corrections in the working tree.** Several findings of this test have repairs that are staged and not yet deployed or tested again. A verdict
  does not count them as proven.
- **Decisions of the owner that are not gaps** and are not listed: the permission to use the signing library, hardware and cloud keys later, no
  AI functions, no office editor, European recognition on hold.
- This is an engineer's reading of standards and laws, not legal advice and not an audit for a certificate. Standards and laws are paraphrased.

**In short.** The application itself holds up well: access, isolation of organizations, sign-in and the audit trail met their controls, most of
them live. The weak side is operation: copies are off by default and no restore was ever tried, the outbound firewall was not in force,
the images' system packages are not watched, and long-term proof of signatures was never tried with a real authority. For a public body,
exchange with other bodies, transfer to an archive and the authorization of the system are still ahead.

## 1. NIST SP 800-53 rev. 5, moderate baseline

Text used: SP 800-53 Release 5.2.0 (27 August 2025) and the moderate baseline of SP 800-53B, taken from NIST's machine-readable
catalogue and profile ([OSCAL content](https://github.com/usnistgov/oscal-content), version 5.2.0). Every moderate control of the
eleven families in scope is listed (218), then six controls outside the baseline that matter here. The other families
(AT, CA, MA, PE, PL, PM, PS, PT, RA) are not assessed: they describe an organization, not a product.

The "-1" controls ask for an organization's own policy. A product cannot meet them, so all of them are the operator's.

### 1.1 Access control (AC)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| AC-1 | A written access policy | **Operator's duty** | The product supplies roles and rules, not the policy |  |
| AC-2 | Accounts are created, approved, changed and removed by rule | **Met** | Users, positions, import, activation: `src/Modules/ODC.Modules.People`; proven live (s6: 10,824 cells without a mismatch) |  |
| AC-2(1) | Automated account management | **Met** | SCIM and the import; SCIM proven live (s5, `scim` cases) |  |
| AC-2(2) | Temporary and emergency accounts end by themselves | **Partly** | Invitations and activation codes expire; an ordinary account has no end date. By reading | R23 |
| AC-2(3) | Expired, unused or orphaned accounts are disabled in time | **Not met** | No code disables a long-unused account (searched `src`); the last sign-in is only shown. By reading | R23 |
| AC-2(4) | Account changes are audited automatically | **Met** | `AuditScopeDecorator`, `PendingAuditInterceptor`; tests `RoleAndAuditTests`, `AuditChangesTests` |  |
| AC-2(5) | People sign out when they stop working | **Operator's duty** | A rule for staff; the product ends an idle sign-in after 1 hour anyway |  |
| AC-2(13) | Accounts of high-risk people are disabled at once | **Met** | Blocking ends every session; proven live (s2b §4) |  |
| AC-3 | Access is enforced on every request | **Met** | `AuthorizationDecorator`, `[RequirePermission]` on every request (`ModuleArchitectureTests`); proven live (s6, s7) |  |
| AC-4 | Information flows are controlled | **Partly** | Between organizations: held live (s7: 1,374 cross-organization and 690 same-organization reads). Out of the stack: the firewall was not applied (s4 F1) | R2 |
| AC-5 | Duties are separated | **Met** | Destruction needs three accounts (`DestructionAct.cs:208`), platform and organization administration are apart. One person with two accounts passes (`docs/OPEN-QUESTIONS.md`, "Номенклатура справ") |  |
| AC-6 | Least privilege | **Partly** | People: met. Processes: `web`, `auth` and `worker` all hold the owner's and the administration account of the databases (`compose.yaml:232-233, 304-305, 376-377`) | R4 |
| AC-6(1) | Security functions are for named people | **Met** | `users.security`, `administration.all`, step-up; proven live (s6, s2b §5) |  |
| AC-6(2) | Administrators use an ordinary account for ordinary work | **Operator's duty** | The product allows it and does not require it |  |
| AC-6(5) | Privileged accounts are restricted | **Met** | `administration.all` is kept apart; an organization's administrator cannot manage a stronger account; proven live (s6) |  |
| AC-6(7) | Privileges are reviewed regularly | **Partly** | The list of people and its export help; no review report or reminder. By reading | R23 |
| AC-6(9) | Use of privileged functions is logged | **Met** | Every command is audited; an administrator's work in another organization twice. By reading, tests `AuditLoggerTests` |  |
| AC-6(10) | Ordinary people cannot run privileged functions | **Met** | Proven live (s6) |  |
| AC-7 | Failed sign-ins are limited | **Partly** | Throttle, device guard, growing lock: proven live (s1, s2b §1, §3). There is no absolute ceiling of failed passwords (`docs/threat-model.md`, "Residual risks") | R28 |
| AC-8 | A notice of use is shown before the sign-in | **Not met** | No such text on the sign-in page (searched the client) | R29 |
| AC-11, workstation lock | The workstation locks itself | **Operator's duty** | Workstations are the organization's |  |
| AC-11(1) | The lock hides the screen | **Operator's duty** | As above |  |
| AC-12 | Sessions end by a rule | **Met** | 1 hour idle, 12 hours at most; ending proven live (s2, s2b §4) |  |
| AC-14 | What works without a sign-in is known and justified | **Met** | `EndpointSecurityTests` lists it; tried live by s1 |  |
| AC-17 | Remote access is governed | **Operator's duty** | Who may work from where is the organization's rule |  |
| AC-17(1) | Remote access is monitored | **Met** | Address, browser and trace in every audit entry (`AuditEntry.cs:56-58`) |  |
| AC-17(2) | Remote access is encrypted | **Met** | TLS 1.2 and 1.3 only; proven live (s1) |  |
| AC-17(3) | It passes managed points | **Met** | One published port, the proxy's; proven live (s4 §1, §2) |  |
| AC-17(4) | Privileged remote commands are governed | **Operator's duty** | Operator commands need a shell on the server; SSH is the operator's |  |
| AC-18 | Wireless access | **Not applicable** | No wireless part |  |
| AC-18(1) | Its authentication and encryption | **Not applicable** | As above |  |
| AC-18(3) | It is disabled where not needed | **Not applicable** | As above |  |
| AC-19 | Mobile devices | **Operator's duty** | The product is a web page; the devices are the organization's |  |
| AC-19(5) | Their storage is encrypted | **Operator's duty** | As above |  |
| AC-20 | Use from external systems | **Operator's duty** | API keys, webhooks and MCP are off until somebody with the permission makes one |  |
| AC-20(1) | Its limits are checked | **Operator's duty** | Keys have scopes, one organization and an end (`ApiKeySurfaceTests`; live s5); the outside system itself is for the organization to check |  |
| AC-20(2) | Portable storage is restricted | **Operator's duty** | A signer's key file often lies on such a drive: a rule for staff |  |
| AC-21 | Sharing is decided by an authorized person | **Met** | Guests are let in only by a member; proven live (s7) after the fix of S7-01, which is staged and not yet retested |  |
| AC-22 | Public content is reviewed | **Met** | The only public content is the verification page, with fixed fields (`DocumentVerificationTests`), and maintenance messages |  |

### 1.2 Audit and accountability (AU)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| AU-1 | An audit policy | **Operator's duty** | `docs/OBSERVABILITY.md` is material for it |  |
| AU-2 | The events to log are chosen | **Met** | 282 named actions in `AuditActions.cs`; every changing command leaves an entry |  |
| AU-3 | Entries say what, when, where, who, with what result | **Met** | `AuditEntry.cs:49-58` |  |
| AU-3(1) | Extra detail | **Met** | The record before and after (`AuditChanges`), secrets masked; no secrets found live (s4 Logs, s5) |  |
| AU-4 | Room for the logs | **Partly** | Files are bounded (31 days, 200 files of 100 MB); the audit trail grows without a limit or a warning of its own. By reading | R19 |
| AU-5 | A failure of logging is noticed | **Met** | A failed sink degrades the readiness (`LogSinkHealth`, `LogSinkHealthTests`); an entry is written in the transaction of its change, so it cannot be lost alone |  |
| AU-6 | Somebody reviews the trail | **Operator's duty** | The audit page, filters and traces are there |  |
| AU-6(1) | Review is automated | **Partly** | Checks of the chain and health signals; no ready alert rules (`docs/OBSERVABILITY.md:195-199`) | R19 |
| AU-6(3) | Sources are correlated | **Met** | One trace identifier in the log, the trail and the error answer (`AuditEntry.cs:114`) |  |
| AU-7 | The trail can be searched and reported | **Met** | Filters, search by trace, `audit-archive show` |  |
| AU-7(1) | Automatically by chosen fields | **Met** | As above; reading the audit log is itself audited |  |
| AU-8 | Reliable time stamps | **Partly** | Times are kept in UTC with offset. No guide tells the operator to synchronize the clock and no start check looks at it (searched `docs`, `deploy`: no NTP) | R8 |
| AU-9 | The trail is protected | **Partly** | Append-only triggers fired live even for the owner (s4 §4); the chain shows later changes (`AuditChain.cs:102, 444`). The anchors are writable by `web` and `auth` (s11-02) | R3 |
| AU-9(4) | Only some administrators manage it | **Partly** | Archiving is an operator's command under another account; but the web process holds that account's password | R4 |
| AU-11 | It is kept as long as needed | **Operator's duty** | Kept without a limit until the operator archives it; how long is the organization's decision |  |
| AU-12 | Every component produces entries | **Partly** | The cabinet: met. PostgreSQL in the stack logs neither connections nor DDL (`compose.yaml:128-135`), so work past the cabinet leaves only what the chain shows | R18 |

### 1.3 Configuration management (CM)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| CM-1 | A policy | **Operator's duty** |  |  |
| CM-2 | A baseline configuration exists | **Met** | `deploy/` with `StackSamplesTests`, `DeploymentSamplesTests`, `ContainerSamplesTests` |  |
| CM-2(2) | It is kept accurate by tools | **Met** | The same tests, `nginx -t` and `systemd-analyze security` in `ci.yml:320-341` |  |
| CM-2(3) | Earlier configurations are kept | **Met** | Git; releases will keep archives |  |
| CM-2(7) | Devices for risky places | **Operator's duty** |  |  |
| CM-3 | Changes are controlled | **Met** | Pull requests and required checks, `CONTRIBUTING.md:25-39, 66-120`; that GitHub enforces them was not verified (s11) |  |
| CM-3(2) | They are tested first | **Met** | `ci.yml` jobs; tests run before the merge |  |
| CM-3(4) | A security person takes part | **Partly** | One maintainer: nobody else reviews (`.github/CODEOWNERS:1-6`) | R22 |
| CM-4 | The effect of a change is analysed | **Met** | `docs/threat-model.md` is to be changed with each new boundary; ADRs |  |
| CM-4(2) | Controls are checked after it | **Met** | `ModuleArchitectureTests`, `IsolationMatrixTests`, `EndpointSecurityTests` |  |
| CM-5 | Few may change the system | **Operator's duty** | Shell and Docker access on the server are the operator's; the repository's settings are to be verified (s11, "Settings the owner must verify") |  |
| CM-6 | Secure settings are set and checked | **Met** | `SettingsValidation.cs` refuses unsafe settings with exit 2 (`SettingsValidationTests`); new warnings for S11-04 and S11-05 are staged |  |
| CM-7 | Only what is needed | **Partly** | One published port, services without a network where possible: proven live (s4 §2). Images carry package managers, shells and setuid programs (s4 F3) | R25 |
| CM-7(1) | Reviewed regularly | **Operator's duty** |  |  |
| CM-7(2) | Unwanted programs do not run | **Partly** | Read-only root, no privileges, no capabilities: proven live (s4 §1); shells and interpreters still run | R25 |
| CM-7(5) | Only allowed software | **Partly** | Images are fixed by digest and read-only; there is no allow list of programs | R25 |
| CM-8 | An inventory of components | **Partly** | CycloneDX for the release archive (`release.yml:92-100`); none for the system packages of the images | R5 |
| CM-8(1) | It changes with each update | **Partly** | For the release, by the build; not for the images | R5 |
| CM-8(3) | Unknown components are found | **Operator's duty** | On the host; the product checks its signing library by SHA-256 (`IitManifest`) |  |
| CM-9 | A plan of configuration management | **Met** | `CONTRIBUTING.md`, `docs/DEPLOYMENT.md:234-240` |  |
| CM-10 | Software licences are respected | **Met** | The SBOM names licences; the permission for the signing library is held by the owner |  |
| CM-11 | What people may install | **Not applicable** | People cannot install anything in the product |  |
| CM-12 | Where information lies is known | **Met** | `DataPlacement` with `DataPlacementTests`; `docs/ORGANIZATION-DATABASES.md` |  |
| CM-12(1) | Tools help to find it | **Partly** | Placement is tested in code; no tool lists the personal data of an installation | R10 |

### 1.4 Contingency planning (CP)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| CP-1 | A policy | **Operator's duty** |  |  |
| CP-2 | A plan with recovery targets | **Partly** | `docs/INCIDENT-RESPONSE.md:221-240` gives the steps; RPO and RTO are not stated as targets | R1 |
| CP-2(1) | Joined with other plans | **Operator's duty** |  |  |
| CP-2(3) | How work resumes | **Partly** | Steps yes, times no | R1 |
| CP-2(8) | Critical assets are named | **Met** | `docs/threat-model.md:24-62`; the Data Protection certificate and the master together open everything |  |
| CP-3 | Training | **Operator's duty** | Twice a year is asked for (`docs/INCIDENT-RESPONSE.md:277-280`) |  |
| CP-4 | The plan is tested | **Not met** | The guide says that it was never exercised on a real server (lines 4-5); s4 and s11 restored nothing | R1 |
| CP-4(1) | Together with other plans | **Operator's duty** |  |  |
| CP-6 | Another place for copies | **Operator's duty** | The guide now requires an append-only copy off the machine (`docs/STACK.md:161-166`); the cabinet copies nothing itself |  |
| CP-6(1) | It does not share the same dangers | **Operator's duty** |  |  |
| CP-6(3) | It can be reached in a disaster | **Operator's duty** |  |  |
| CP-7 | Another place to run | **Operator's duty** | Nothing ties the product to one machine; moving was not tried |  |
| CP-7(1) | It is apart | **Operator's duty** |  |  |
| CP-7(2) | It can be reached | **Operator's duty** |  |  |
| CP-7(3) | Priority of service | **Operator's duty** |  |  |
| CP-8 | Telecommunications | **Operator's duty** |  |  |
| CP-8(1) | Priority | **Operator's duty** |  |  |
| CP-8(2) | No single point of failure | **Operator's duty** |  |  |
| CP-9 | Backups of people's data, system and documents | **Partly** | `backup` for each organization and the platform; the schedule is off by default (`docs/CONFIGURATION.md:24`), and the tested stack held no dump at all (s4 §3) | R1 |
| CP-9(1) | Backups are tested | **Partly** | Each scheduled copy is read back whole (`VerifyAfter`); no real restore was exercised | R1 |
| CP-9(8) | Backups are encrypted | **Met** | `OrganizationBackups`, `PlatformBackups`, tests `PlatformBackupTests`. By reading: s4 had no dump to inspect |  |
| CP-10 | Recovery to a known state | **Partly** | `restore` verifies the whole copy before it changes anything; tested by integration tests, not on a real server | R1 |
| CP-10(2) | Transactions are recovered | **Met** | PostgreSQL's WAL and the transactional outbox; services killed live came back without loss (`docs/STACK.md:307-360`) |  |

### 1.5 Identification and authentication (IA)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| IA-1 | A policy | **Operator's duty** |  |  |
| IA-2 | Every person is identified | **Met** | Personal accounts only; proven live (s2) |  |
| IA-2(1) | A second factor for privileged accounts | **Met** | Mandatory for everyone; proven live (s2 §2) |  |
| IA-2(2) | A second factor for the others | **Met** | As above |  |
| IA-2(8) | Replay does not work | **Met** | Codes, recovery codes and pending sign-ins work once; proven live (s2b §2, §8) |  |
| IA-2(12) | US government cards | **Not applicable** | A United States requirement |  |
| IA-3 | Devices are identified | **Partly** | Services: mutual TLS with name pinning, proven live (s4 §7). People's devices: sessions bound to a device only in browsers that support it. The broker accepts a password without a client certificate (s4 §5) | R26 |
| IA-4 | Identifiers are managed | **Met** | One address per account; identifiers are never reused |  |
| IA-4(4) | The kind of person is visible | **Met** | Employee, guest and invited signer are told apart |  |
| IA-5 | Authenticators are managed | **Met** | No default or handed-out passwords; replacement and reset are told to the owner; proven live (s2, s2b) |  |
| IA-5(1) | Password rules | **Met** | 12 to 128 characters, breach check, PBKDF2-SHA512 with 220,000 iterations (`CabinetPasswordHasher.cs:21`) |  |
| IA-5(2) | Public-key authentication | **Met** | Passkeys and mutual TLS; proven live (s2b §7, s4 §7) |  |
| IA-5(6) | Authenticators are protected | **Met** | Encrypted with Data Protection; the people's own care is the organization's |  |
| IA-6 | Feedback hides secrets | **Met** | Uniform answers and times; proven live (s1, s2b §10) |  |
| IA-7 | Validated cryptographic modules | **Not applicable** | FIPS 140 validation is a United States requirement; the Ukrainian one is in section 8 |  |
| IA-8 | Outside people are identified | **Met** | Invited signers by a key and a signed statement; by reading |  |
| IA-8(1) | US cards of other agencies | **Not applicable** |  |  |
| IA-8(2) | Outside authenticators | **Met** | Qualified certificates of listed providers. By reading |  |
| IA-8(4) | Standard profiles | **Met** | OpenID Connect with PKCE; code review only (s2, OIDC) |  |
| IA-11 | Confirming again before dangerous actions | **Met** | Ten minutes, `[RequiresStepUp]`; proven live (s2b §5) |  |
| IA-12 | Identity is proven at enrolment | **Operator's duty** | The administrator knows whom they add; the taxpayer number is proven by a signature |  |
| IA-12(2) | Evidence of identity | **Operator's duty** |  |  |
| IA-12(3) | It is validated | **Operator's duty** | For signers the product helps: `TaxNumberConfirmation` keeps the signed proof |  |
| IA-12(5) | The address is confirmed | **Met** | Activation by a code to the address; proven live (s2 §4) |  |

### 1.6 Incident response (IR)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| IR-1 | A policy | **Operator's duty** |  |  |
| IR-2 | Training | **Operator's duty** |  |  |
| IR-3 | Exercises | **Not met** | One scenario of eight was tried (`docs/INCIDENT-RESPONSE.md:4-5`) | R1 |
| IR-3(2) | With other plans | **Operator's duty** |  |  |
| IR-4 | Incidents are handled in steps | **Met** | Scenarios А to Ж, lines 86-270 |  |
| IR-4(1) | With automated help | **Partly** | Commands and health signals; no ready alerts | R19 |
| IR-5 | Incidents are recorded | **Operator's duty** | The guide asks for a report within a week (272-275) |  |
| IR-6 | They are reported | **Operator's duty** | CERT-UA and the regulator are named; duties and terms are left to a lawyer (8-25) |  |
| IR-6(1) | With automated help | **Partly** | Signals for monitoring; no message is sent by itself | R19 |
| IR-6(3) | To suppliers | **Partly** | `SECURITY.md:37-47` receives reports; how the owner tells installations is not written | R19 |
| IR-7 | Help for people | **Met** | Requests to the support, the manual |  |
| IR-7(1) | It is easy to find | **Met** | The same, inside the product |  |
| IR-8 | A plan | **Partly** | The plan exists; its contacts are blank until the operator fills them | R1 |

### 1.7 Media protection (MP)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| MP-1 | A policy | **Operator's duty** |  |  |
| MP-2 | Few reach the media | **Operator's duty** | On the server: private folders, secrets 0400 (proven live, s4 §3) |  |
| MP-3 | Media are marked | **Operator's duty** |  |  |
| MP-4 | Media are kept safely | **Operator's duty** | Files and backups are encrypted by the product; the databases themselves are not, so the disk must be (`docs/DEPLOYMENT.md:55`) |  |
| MP-5 | And carried safely | **Met** | Backups leave the server already encrypted. By reading |  |
| MP-6 | Media are cleaned before reuse | **Operator's duty** | Destroying an organization's key makes its files unreadable, which helps |  |
| MP-7 | Use of removable media | **Operator's duty** |  |  |

### 1.8 System acquisition and development (SA)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| SA-1 | A policy | **Operator's duty** |  |  |
| SA-2 | Resources for security | **Operator's duty** |  |  |
| SA-3 | A life cycle with security in it | **Met** | Threat model, reviews in `docs/reviews`, CI gates |  |
| SA-4 | Security in purchasing | **Operator's duty** |  |  |
| SA-4(1) | Controls are described | **Met** | `docs/SECURITY-DESIGN.md` |  |
| SA-4(2) | And their design | **Met** | `docs/ARCHITECTURE.md`, eleven ADRs |  |
| SA-4(9) | Ports and services are listed | **Met** | `docs/STACK.md:63-90, 127-133`; agrees with the live matrix (s4 §2) |  |
| SA-4(10) | US cards | **Not applicable** |  |  |
| SA-5 | Guides for administrators and people | **Met** | `docs/`, the manual in the product |  |
| SA-8 | Principles of secure design | **Met** | Fail closed, least privilege of roles, isolation; held live by s6 and s7 |  |
| SA-9 | Outside services | **Operator's duty** | Providers of trust services, mail, storage: agreements are the operator's |  |
| SA-9(2) | Their ports and protocols are known | **Met** | The list of outside addresses (`docs/STACK.md:117-144`) |  |
| SA-10 | The developer controls the code's configuration | **Met** | Git, locked packages, pinned actions, the migration gate (`ci.yml:353-393`) |  |
| SA-11 | The developer tests security | **Met** | Unit, integration, architecture and end-to-end tests, CodeQL, this test |  |
| SA-15 | Tools and standards of development | **Met** | Analyzers with warnings as errors, banned APIs |  |
| SA-15(3) | Critical parts are found | **Met** | `CODEOWNERS`, assets of the threat model |  |
| SA-22 | No unsupported components | **Met** | Versions checked by s11; the start refuses an old runtime (`RuntimeVersion.cs`) and warns of an old PostgreSQL |  |

### 1.9 System and communications protection (SC)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| SC-1 | A policy | **Operator's duty** |  |  |
| SC-2 | Administration is apart from ordinary use | **Partly** | Separate pages and permissions, the same address and process; operator commands are apart | R4 |
| SC-4 | Nothing leaks through shared resources | **Met** | A database, roles and key per organization; proven live (s7) |  |
| SC-5 | Denial of service is resisted | **Partly** | Limits at the proxy, per address and per person: proven live (s1). An 18-second scan of a small archive (S9-02) and a missing limit across processes remain | R27 |
| SC-7 | The boundary is guarded | **Partly** | One entry: proven live. Exits: the firewall was not applied (s4 F1) | R2 |
| SC-7(3) | Few points of access | **Met** | `127.0.0.1:443` alone; proven live (s4 §1) |  |
| SC-7(4) | Telecommunication services | **Operator's duty** |  |  |
| SC-7(5) | Denied unless allowed | **Partly** | Inwards yes. Outwards only once `stack-egress.sh` has run; it does not outlive a restart and covers IPv4 only (`stack-egress.sh:24-25`) | R2 |
| SC-7(7) | Split tunnels | **Operator's duty** |  |  |
| SC-7(8) | Traffic out goes through a proxy | **Partly** | The signing relay checks hosts and addresses; the rest leaves directly by the firewall's rules | R2 |
| SC-8 | Data in transit are protected | **Met** | TLS outside, mutual TLS or TLS inside, the database by its socket; proven live (s1, s4 §3). `web` to the proxy is plain HTTP inside one machine |  |
| SC-8(1) | By cryptography | **Met** | As above |  |
| SC-10 | Connections end | **Met** | Idle time limits at the proxy and in the sign-in |  |
| SC-12 | Keys are made and managed | **Partly** | File keys and the token key can be changed; the key of the audit chain cannot (`docs/INCIDENT-RESPONSE.md:153`), and most internal certificates end unnoticed (`docs/STACK.md:167-169`) | R21 |
| SC-13 | Sound cryptography | **Met** | AES-256-GCM, HKDF-SHA256, ES256, SHA-2 (`EncryptedFile.cs:13-16`). National certification: section 8 |  |
| SC-15 | Cameras and microphones | **Not applicable** | None are used |  |
| SC-17 | Certificates of a public key infrastructure | **Partly** | Issued by the stack's own authority for 397 days; see SC-12 | R21 |
| SC-18 | Mobile code | **Met** | Strict CSP, the signing library checked by SHA-256 before it runs; s10 |  |
| SC-20 | Trusted name service | **Operator's duty** |  |  |
| SC-21 | Trusted resolver | **Operator's duty** | The product still refuses private addresses after resolving (`PublicAddresses.cs`) |  |
| SC-22 | A robust name service | **Operator's duty** |  |  |
| SC-23 | Sessions are authentic | **Met** | `__Host-` cookies, rotation, CSRF tokens; proven live (s2 §3) |  |
| SC-28 | Data at rest are protected | **Partly** | Files and backups are encrypted. The databases are not, extracted texts of documents among them (`docs/threat-model.md`, Assets) | R24 |
| SC-28(1) | By cryptography | **Partly** | As above; the guide asks for an encrypted disk | R24 |
| SC-39 | Processes are isolated | **Met** | A container per service, hostile files in a process of their own; proven live (s4 §1, §7) |  |

### 1.10 System and information integrity (SI)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| SI-1 | A policy | **Operator's duty** |  |  |
| SI-2 | Flaws are repaired in time | **Partly** | Terms in `SECURITY.md:18-25`; the system packages of the images are neither versioned nor watched (s11-03) | R5 |
| SI-2(2) | The state is known automatically | **Partly** | Daily for NuGet and npm (`vulnerabilities.yml:13-62`), not for images | R5 |
| SI-3 | Protection from malicious code | **Partly** | clamd works and refused EICAR live (s3b); the scan is off until its profile is started (`compose.yaml:541-593`), with a notice (`UnscannedUploadsNotice.cs`) | R9 |
| SI-4 | The system is monitored | **Operator's duty** | Metrics, traces, health and an optional log store are ready |  |
| SI-4(2) | In near real time by tools | **Partly** | Signals yes, rules no | R19 |
| SI-4(4) | Traffic in and out | **Partly** | The proxy logs what comes in; refused exits are not logged | R2 |
| SI-4(5) | It warns by itself | **Partly** | Readiness degrades; sending the alert is the operator's | R19 |
| SI-5 | Advisories are followed | **Met** | Daily comparison, Dependabot, a table of PostgreSQL's releases (`PostgresReleases.cs`) |  |
| SI-7 | Integrity of software and data | **Partly** | Release archives, the signing library and files are checked; the stack is built from a branch without an attestation (s11-03) | R6 |
| SI-7(1) | Checks run regularly | **Met** | The audit chain every 15 minutes; case files when `Documents:LongTerm` is on |  |
| SI-7(7) | A finding leads to a reaction | **Met** | A broken chain is critical, audited and degrades the readiness; scenario in the incident guide |  |
| SI-8 | Protection from spam | **Operator's duty** | The product receives no mail |  |
| SI-8(2) | Its updates | **Operator's duty** |  |  |
| SI-10 | Input is checked | **Met** | `RequestContracts`, parsers with limits; held live (s3, s3b). Three answers 500 (S3-01, S3B-01, S3B-02) harmed nothing and are staged for repair |  |
| SI-11 | Errors reveal nothing | **Met** | Problem answers with a trace only; proven live (s1, s3) |  |
| SI-12 | Information is kept and removed by rule | **Partly** | Retention exists for logs, notifications, appeals, cases; no single schedule, and none for the audit trail | R10 |
| SI-16 | Memory is protected | **Met** | Managed code; native parsers run apart; no-execute and address randomization are the system's |  |

### 1.11 Supply chain (SR)

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| SR-1 | A policy | **Operator's duty** |  |  |
| SR-2 | A supply chain plan | **Partly** | `CONTRIBUTING.md` and `SECURITY.md` cover parts; there is no single plan | R22 |
| SR-2(1) | A team for it | **Operator's duty** | One maintainer |  |
| SR-3 | Controls and processes | **Met** | One package source, lock files, a delay of three days, pinned actions and images |  |
| SR-5 | How to acquire safely | **Met** | The operator can verify a release (`docs/DEPLOYMENT.md:82`); no release exists yet |  |
| SR-6 | Suppliers are assessed | **Partly** | Origin of the signing library is recorded and checked (`tools/IitProvenance`); no regular review of suppliers | R22 |
| SR-8 | Agreements to be told | **Operator's duty** |  |  |
| SR-10 | Components are inspected | **Met** | SHA-256 of native modules, base images by digest |  |
| SR-11 | Components are genuine | **Partly** | Met for the release way; not for the stack way | R6 |
| SR-11(1) | Training against counterfeits | **Operator's duty** |  |  |
| SR-11(2) | Control while serviced | **Operator's duty** |  |  |
| SR-12 | Disposal of components | **Operator's duty** |  |  |

### 1.12 Outside the moderate baseline, chosen because the product relies on them

| Control | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| AU-9(3) | Cryptography protects the trail | **Met** | Keyed links and sealed checkpoints (`AuditChain.cs:102, 136`; `AuditChainTests`). Up to 15 minutes of the newest entries can be cut unseen (`docs/OBSERVABILITY.md:130-131`) |  |
| AU-10 | A person cannot deny an action | **Met** | Signatures bound to a proven number, a chained trail. An administrator of the server can still act as the server |  |
| SR-4 | Origin of components | **Partly** | SBOM and attestation of the release; not of the images | R6 |
| SA-15(13) | A set form of log records (new in 5.2.0) | **Met** | JSON events with set fields: the stack turns them on (`compose.yaml:55`); outside it the default is text |  |
| SA-24 | Design for resilience (new in 5.2.0) | **Partly** | Failures of the companions were survived live; the database and the machine are single | R20 |
| SI-2(7) | Root causes are analysed (new in 5.2.0) | **Met** | Reviews name the cause and leave a test (`docs/reviews`) |  |

## 2. Containers and the database

### 2.1 NIST SP 800-190

Text used: SP 800-190, final, September 2017 ([NIST](https://csrc.nist.gov/pubs/sp/800/190/final)); no newer revision is listed.

| Section | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 4.1.1 Image vulnerabilities | Scan every layer, block bad images | **Partly** | Packages of the applications are checked daily; the system packages never (`vulnerabilities.yml:20-62`; s11-03) | R5 |
| 4.1.2 Image configuration | Non-root, minimal, no remote shells | **Partly** | Non-root, no sshd: proven live (s4 §1). Not minimal (s4 F3) | R25 |
| 4.1.3 Embedded malware | Watch images for it | **Partly** | Bases fixed by digest, NuGet and npm locked; no scan of the finished image | R5 |
| 4.1.4 Clear-text secrets in images | None | **Met** | None in the layers' history: proven live (s4 §10); the build stops on key files (`deploy/container/Dockerfile:38-43`) |  |
| 4.1.5 Untrusted images | Only known, signed images | **Partly** | Digests of known publishers; the cabinet's own images carry no attestation | R6 |
| 4.2.1 Insecure connection to registries | Encrypted | **Met** | Docker's default; no insecure registry is configured in the repository |  |
| 4.2.2 Stale images in registries | Removed | **Not applicable** | No registry: the images are built on the machine |  |
| 4.2.3 Access to registries | Restricted | **Not applicable** | As above |  |
| 4.3.1 Unbounded administrative access | Restricted | **Operator's duty** | Compose has no accounts of its own: whoever may use Docker has the machine |  |
| 4.3.2 Unauthorized access to the orchestrator | Strong sign-in | **Operator's duty** | The machine's accounts and SSH |  |
| 4.3.3 Poorly separated traffic between containers | Separate networks | **Met** | A network for each link, the inner ones without a way out (`compose.yaml:812-825`); the matrix held live (s4 §2) |  |
| 4.3.4 Mixing of sensitivity levels | Apart by sensitivity | **Partly** | Hostile files have their own container; everything still shares one machine and kernel (`docs/threat-model.md`, "Residual risks") | R20 |
| 4.3.5 Trust of nodes | Nodes are known | **Not applicable** | One machine, no cluster |  |
| 4.4.1 Vulnerabilities of the runtime | Keep it updated | **Operator's duty** | Docker Engine is the operator's |  |
| 4.4.2 Unbounded network access from containers | Limit exits | **Partly** | The script exists and its fix is staged; it was not applied (s4 F1) and has not been tested since | R2 |
| 4.4.3 Insecure runtime configuration | Follow the CIS benchmark | **Met** | Section 2.2 |  |
| 4.4.4 Vulnerabilities of the application | Read-only root, narrow profiles | **Met** | Read-only root, default seccomp, no capabilities: proven live (s4 §1). AppArmor was absent in that test kernel |  |
| 4.4.5 Rogue containers | Separate environments, audited starts | **Operator's duty** |  |  |
| 4.5.1 Large attack surface of the host | A small dedicated system | **Operator's duty** | The guide names the requirements (`docs/STACK.md:29-61`) |  |
| 4.5.2 Shared kernel | Do not mix containers with other work | **Operator's duty** |  |  |
| 4.5.3 Vulnerable components of the host | Update | **Operator's duty** |  |  |
| 4.5.4 People's access to the host | Few, logged | **Operator's duty** |  |  |
| 4.5.5 Changes to the host's files | Mount little, read-only | **Partly** | Only files of configuration, secrets and volumes; the backups are writable by three processes (s11-02) | R3 |
| 4.6 Hardware root of trust | Measured start | **Operator's duty** | Outside the product |  |

### 2.2 CIS Docker Benchmark

Version: the current one is 1.8.0; its text needs a registration and was **not** read. The list below is taken from Docker's own
open check tool ([docker-bench-security](https://github.com/docker/docker-bench-security)), which follows an earlier version
(1.6/1.7), so a number may differ in 1.8.0. Section 7 (Swarm) does not apply.

**Host and daemon (sections 1 to 3).** The daemon belongs to the operator. s4 looked at containers, not at the daemon's settings,
so none of these has a live verdict.

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 1.1.1 | A separate partition for Docker | **Operator's duty** |  |  |
| 1.1.2 | Only trusted people control the daemon | **Operator's duty** |  |  |
| 1.1.3 | Audit the daemon | **Operator's duty** |  |  |
| 1.1.4 | Audit `/run/containerd` | **Operator's duty** |  |  |
| 1.1.5 | Audit `/var/lib/docker` | **Operator's duty** |  |  |
| 1.1.6 | Audit `/etc/docker` | **Operator's duty** |  |  |
| 1.1.7 | Audit `docker.service` | **Operator's duty** |  |  |
| 1.1.8 | Audit containerd's socket | **Operator's duty** |  |  |
| 1.1.9 | Audit `docker.sock` | **Operator's duty** |  |  |
| 1.1.10 | Audit `/etc/default/docker` | **Operator's duty** |  |  |
| 1.1.11 | Audit `daemon.json` | **Operator's duty** |  |  |
| 1.1.12 | Audit containerd's configuration | **Operator's duty** |  |  |
| 1.1.13 | Audit `/etc/sysconfig/docker` | **Operator's duty** |  |  |
| 1.1.14 | Audit `containerd` | **Operator's duty** |  |  |
| 1.1.15 | Audit `containerd-shim` | **Operator's duty** |  |  |
| 1.1.16 | Audit `containerd-shim-runc-v1` | **Operator's duty** |  |  |
| 1.1.17 | Audit `containerd-shim-runc-v2` | **Operator's duty** |  |  |
| 1.1.18 | Audit `runc` | **Operator's duty** |  |  |
| 1.2.1 | The host is hardened | **Operator's duty** |  |  |
| 1.2.2 | Docker is up to date | **Operator's duty** |  |  |
| 2.1 | Run the daemon without root if possible | **Operator's duty** | Not tried with this stack; the egress script needs the root daemon's chains |  |
| 2.2 | No traffic between containers on the default bridge | **Met** | No service uses the default bridge (`compose.yaml:812-825`) |  |
| 2.3 | Log level "info" | **Operator's duty** | Docker's default |  |
| 2.4 | Docker may change iptables | **Operator's duty** | Docker's default; the egress script depends on it |  |
| 2.5 | No insecure registries | **Operator's duty** | None is asked for |  |
| 2.6 | No aufs driver | **Operator's duty** |  |  |
| 2.7 | TLS for a remote daemon | **Operator's duty** | The guide opens no remote daemon |  |
| 2.8 | Default ulimits | **Operator's duty** | The compose file sets what it needs itself |  |
| 2.9 | User namespaces | **Operator's duty** | Not used; no process of the stack but the proxy's master is root |  |
| 2.10 | The default cgroup | **Operator's duty** |  |  |
| 2.11 | Base device size | **Operator's duty** |  |  |
| 2.12 | Authorization of Docker's clients | **Operator's duty** |  |  |
| 2.13 | Central logs | **Operator's duty** | The `logs` profile offers one |  |
| 2.14 | No new privileges by default | **Operator's duty** | Every service sets it itself |  |
| 2.15 | Live restore | **Operator's duty** |  |  |
| 2.16 | No userland proxy | **Operator's duty** | Docker's default is on; not inspected |  |
| 2.17 | A custom seccomp profile where fitting | **Operator's duty** | The default one is applied |  |
| 2.18 | No experimental features | **Operator's duty** |  |  |
| 3.1–3.24 | Owner and rights of the daemon's 24 files and sockets | **Operator's duty** | Counted as one line; no check was run |  |

**Images (section 4).**

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 4.1 | A user in the image | **Met** | `Dockerfile:92`, `services/processing/Dockerfile:75`; proven live |  |
| 4.2 | Trusted base images | **Met** | Official images by digest (`Dockerfile:15, 28, 50`) |  |
| 4.3 | No unnecessary packages | **Partly** | s4 F3 | R25 |
| 4.4 | Images are scanned and rebuilt | **Not met** | No scan; a plain rebuild could keep old packages. The guide now says `--pull --no-cache` (`docs/STACK.md:150-157`) | R5 |
| 4.5 | Content trust | **Not applicable** | Docker is retiring this mechanism; the attestation is the answer (R6) |  |
| 4.6 | A health check in the image | **Met** | `Dockerfile:95`, `services/processing/Dockerfile:79` |  |
| 4.7 | No update instruction alone | **Met** | Update and install stand in one instruction (`Dockerfile:56-63`) |  |
| 4.8 | setuid programs removed | **Not met** | Present (s4 F3); `no-new-privileges` makes them useless | R25 |
| 4.9 | COPY, not ADD | **Partly** | One `ADD` of an address, with its SHA-256 (`Dockerfile:55`): safe as written | None needed; accept |
| 4.10 | No secrets | **Met** | Proven live (s4 §10) |  |
| 4.11 | Verified packages | **Met** | Signed apt sources, locked NuGet and pnpm |  |
| 4.12 | Signed artifacts are checked | **Partly** | `COPY` of a verified release is possible (`Dockerfile:5-8`), not the usual way | R6 |

**Running containers (section 5) and operations (section 6).** "Live" means s4's inspection of ten containers.

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 5.1 | Swarm is off when unused | **Operator's duty** | Not inspected |  |
| 5.2 | An AppArmor profile | **Operator's duty** | Absent live: the WSL kernel has none. On a usual Linux server Docker applies its own |  |
| 5.3 | SELinux options | **Operator's duty** | Where the system uses SELinux; mounts carry no labels, not tried |  |
| 5.4 | Few capabilities | **Met** | None; the proxy has four. Live |  |
| 5.5 | No privileged containers | **Met** | Live |  |
| 5.6 | No sensitive folders of the host | **Met** | `compose.yaml`, volumes; live |  |
| 5.7 | No sshd | **Met** | None is installed by the Dockerfiles; by reading |  |
| 5.8 | No privileged ports | **Partly** | 443 is one, by purpose | None needed; accept |
| 5.9 | Only needed ports | **Met** | Live |  |
| 5.10 | Not the host's network | **Met** | Live |  |
| 5.11 | Memory limits | **Met** | Live |  |
| 5.12 | CPU limits | **Met** | Live |  |
| 5.13 | Read-only root | **Met** | Live |  |
| 5.14 | Ports bound to one address | **Met** | `127.0.0.1` by default (`compose.yaml:744-797`); live |  |
| 5.15 | Restart at most five times | **Partly** | `unless-stopped`: a service of one machine should come back by itself | None needed; accept |
| 5.16 | Not the host's processes | **Met** | By reading |  |
| 5.17 | Not the host's IPC | **Met** | By reading |  |
| 5.18 | No devices of the host | **Met** | By reading |  |
| 5.19 | ulimits set where needed | **Met** | Core dumps off (`compose.yaml:77-84`) |  |
| 5.20 | No shared mount propagation | **Met** | By reading |  |
| 5.21 | Not the host's UTS | **Met** | By reading |  |
| 5.22 | seccomp is on | **Met** | Live |  |
| 5.23 | No privileged exec | **Operator's duty** |  |  |
| 5.24 | No root exec | **Operator's duty** | Operator commands refuse root: live (s4 §11) |  |
| 5.25 | cgroups are used as intended | **Met** | By reading |  |
| 5.26 | No new privileges | **Met** | Live |  |
| 5.27 | Health is checked | **Met** | `compose.yaml`; seen healthy live |  |
| 5.28 | The newest image | **Partly** | Fixed digests raised by Dependabot; system packages as in 4.4 | R5 |
| 5.29 | A limit of processes | **Met** | Live |  |
| 5.30 | Not `docker0` | **Met** | `compose.yaml:812-825`; by reading |  |
| 5.31 | Not the host's user namespace | **Met** | By reading |  |
| 5.32 | The Docker socket is not mounted | **Met** | By reading and live mounts |  |
| 6.1 | No heap of old images | **Operator's duty** |  |  |
| 6.2 | No heap of old containers | **Operator's duty** |  |  |

### 2.3 CIS PostgreSQL Benchmark

Version: the product runs PostgreSQL 19; no CIS benchmark for 19 was found. Used: the PostgreSQL 17 Benchmark 1.0.0 (27 January 2025),
read from a copy on another site, so its text could not be compared with CIS's own. Subject: the stack's `db`; for a
server of the operator's own, `docs/DEPLOYMENT.md:10-39, 225-232` is the instruction. Item 1.5 could not be read.

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 1.1 | Packages from authorized sources | **Met** | The official image by digest (`compose.yaml:123`) |  |
| 1.2 | Only required packages | **Met** | One image, `citext` and `pg_trgm` only; live (s4 §4) |  |
| 1.3 | The service starts by itself | **Met** | `restart: unless-stopped` |  |
| 1.4 | The cluster is initialized well | **Partly** | ICU, UTF-8, SCRAM (`compose.yaml:137-140`). Checksums are asked for in the guide and not named in the stack; PostgreSQL 18 and later turn them on by default, not confirmed live | R18 |
| 1.6 | No `PGPASSWORD` in profiles | **Met** | Passwords only as mounted files; live (s4 §3) |  |
| 1.7 | No `PGPASSWORD` in processes | **Met** | Environments inspected live |  |
| 2.1 | umask 077 | **Met** | The image's data folder is private; by reading |  |
| 2.2 | The extension folder is protected | **Met** | Read-only root; live |  |
| 2.3 | psql history is off | **Met** | No writable home |  |
| 2.4 | No passwords in a service file | **Met** | None exists |  |
| 3.1.2 | Where logs go | **Met** | The container's error stream |  |
| 3.1.3 | The collector is on | **Not applicable** | Docker collects the stream |  |
| 3.1.4 | The log folder | **Not applicable** | As above |  |
| 3.1.5 | The file's name | **Not applicable** |  |  |
| 3.1.6 | The file's rights | **Not applicable** |  |  |
| 3.1.7 | Truncation | **Not applicable** |  |  |
| 3.1.8 | A file's age | **Not applicable** |  |  |
| 3.1.9 | A file's size | **Not applicable** | Docker keeps five files of 20 MB (`compose.yaml:19-25`) |  |
| 3.1.10–3.1.13 | syslog settings (four items) | **Not applicable** | syslog is not used; counted as one line |  |
| 3.1.14 | Level of messages | **Met** | The default, `warning` |  |
| 3.1.15 | Level of failed statements | **Met** | The default, `error` |  |
| 3.1.16–3.1.18 | Debug output is off (three items) | **Met** | Defaults; counted as one line |  |
| 3.1.19 | Pretty print on | **Met** | Default |  |
| 3.1.20 | Connections are logged | **Not met** | Not set in the stack; the guide recommends it for a server of one's own (`docs/DEPLOYMENT.md:229`) | R18 |
| 3.1.21 | Disconnections are logged | **Not met** | As above | R18 |
| 3.1.22 | Verbosity of errors | **Partly** | Default, not chosen | R18 |
| 3.1.23 | Host names are not resolved | **Met** | Default |  |
| 3.1.24 | A useful line prefix | **Partly** | Default: time and process, no user or database | R18 |
| 3.1.25 | DDL is logged | **Not met** | Not set | R18 |
| 3.1.26 | Time zone of the log | **Met** | UTC in the container |  |
| 3.2 | pgAudit | **Not met** | Not in the image and not in the guide; the cabinet's own trail covers people, not work past it | R18 |
| 4.1 | No interactive sign-in of `postgres` | **Met** | A container without a login |  |
| 4.2 | sudo is set up | **Operator's duty** | On the host |  |
| 4.3 | Excess administrative rights removed | **Met** | Live: no role of the cabinet is a superuser (s4 §4); checked at every start (`DatabaseInitializer.cs:150`) |  |
| 4.4 | Unused accounts locked | **Met** | A suspended organization's role is `NOLOGIN` |  |
| 4.5 | Function privileges | **Met** | Live: the application role reaches no server file (s4 §4) |  |
| 4.6 | Data privileges | **Met** | Table by table (`OrganizationDatabaseAdmin.cs`, `MasterRoleTests`); live |  |
| 4.7 | Row security where fitting | **Not applicable** | Isolation is by database, which is stronger here |  |
| 4.8 | `set_user` | **Not met** | Not used; `odc_admin` is a separate account instead | R18 |
| 4.9 | Predefined roles | **Met** | A role that is a member of one is refused |  |
| 5.1 | No password on a command line | **Met** | `deploy/container/db-accounts.sh:4-11` |  |
| 5.2 | Listening on chosen addresses | **Met** | None at all (`compose.yaml:130`); live |  |
| 5.3 | Local sign-in is set up | **Partly** | SCRAM; the socket is open to every local user, `0777` (s4 F2) | R31 |
| 5.4 | Host sign-in is set up | **Partly** | SCRAM, but the last line admits every address; without effect while nothing listens (s4 F2) | R31 |
| 5.5 | A limit of connections per account | **Met** | `OrganizationDatabaseAdmin.cs:148` |  |
| 6.1 | Attack surface is understood | **Operator's duty** |  |  |
| 6.2 | Settings of a backend | **Met** | Defaults |  |
| 6.3 | Settings of the postmaster | **Met** | `compose.yaml:128-135` |  |
| 6.4 | Settings of SIGHUP | **Met** | Unsafe ones are reported at the start (`DatabaseInitializer.cs:153`) |  |
| 6.5 | Settings of a superuser | **Met** | Nobody of the cabinet can change them |  |
| 6.6 | Settings of a user | **Met** | Time limits per role; live |  |
| 6.7 | FIPS cryptography | **Not applicable** | A United States requirement |  |
| 6.8 | TLS | **Met** | Not needed on a socket; `VerifyFull` is forced for another machine (`DatabaseTransport.cs`) |  |
| 6.9 | TLS 1.3 or newer | **Operator's duty** | The guide asks for 1.2 at least (`docs/DEPLOYMENT.md:32`) |  |
| 6.10 | Weak ciphers off | **Operator's duty** |  |  |
| 6.11 | pgcrypto where needed | **Not applicable** | The application encrypts |  |
| 7.1 | A replication account | **Operator's duty** | No replica in the stack |  |
| 7.2 | Replication commands are logged | **Operator's duty** |  |  |
| 7.3 | Base backups | **Operator's duty** | pgBackRest or Barman are advised (`docs/DEPLOYMENT.md:231`) |  |
| 7.4 | WAL archive | **Operator's duty** | As above; the stack has none |  |
| 7.5 | Replication parameters | **Operator's duty** |  |  |
| 8.1 | Files outside the data folder | **Met** | One volume |  |
| 8.2 | pgBackRest is set up | **Operator's duty** | See 7.3 |  |
| 8.3 | Other settings | **Met** |  |  |

## 3. Services, logs, incidents, development and the supply chain

### 3.1 NIST SP 800-204 (security strategies for microservices)

Text used: SP 800-204, August 2019 ([PDF](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-204.pdf)). The product is a
modular monolith in several roles with companion services, so the strategies are read for the links between those processes.

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| MS-SS-1 | Strong authentication, tokens short and signed | **Met** | ES256 for five minutes, the private key only in `auth`; proven live (s2b, s4 §3) |  |
| MS-SS-2 | Central and fine access rules | **Met** | `AuthorizationDecorator` in every process; live (s6) |  |
| MS-SS-3 | A trusted registry of services | **Not applicable** | Fixed addresses in the compose file, no discovery |  |
| MS-SS-4 | Protected links between services | **Partly** | Mutual TLS to `processing` and `auth`: live (s4 §7, s2b). TLS with a password alone to the broker and the cache | R26 |
| MS-SS-5 | Monitoring | **Partly** | Metrics and traces are made; rules and boards are the operator's | R19 |
| MS-SS-6 | Circuit breakers | **Met** | Time limits, 503 with `Retry-After`, no fall back; failures tried live (`docs/STACK.md:307-360`) |  |
| MS-SS-7 | Load balancing | **Met** | A documented recipe that keeps a browser on one process (`deploy/nginx/odc.conf:31-46`) |  |
| MS-SS-8 | Rate limits | **Met** | Proxy, address, person; live (s1). The counts are in each process's memory |  |
| MS-SS-9 | New versions are introduced safely | **Partly** | No gradual introduction: an update stops the cabinet (`docs/DEPLOYMENT.md:234-240`) | R20 |
| MS-SS-10 | Session data are kept safely | **Met** | State in the database, encrypted cookies |  |
| MS-SS-11 | Credential stuffing | **Met** | Throttle, device guard, breach list, second factor; live (s2b) |  |
| MS-SS-12 | The gateway | **Met** | One proxy with TLS and limits; it holds no identity, the application checks |  |
| MS-SS-13 | A service mesh | **Not applicable** | None; section 3.2 asks the same questions |  |

### 3.2 NIST SP 800-204A (service mesh)

Text used: May 2020 ([PDF](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-204A.pdf)). There is no mesh. The recommendations
that make sense without one are judged by their purpose. The document gives the number 22 twice.

| No. | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| SM-DR1 | Only allowed traffic reaches a service | **Met** | Networks and listening addresses; live (s4 §2) |  |
| SM-DR2 | A service reaches only the services it needs | **Met** | As above |  |
| SM-DR3 | Protocol translation | **Not applicable** |  |  |
| SM-DR4 | Extensible proxies | **Not applicable** |  |  |
| SM-DR5 | Proxies change without a restart | **Not applicable** |  |  |
| SM-DR6 | A service talks to its proxy over loopback, proxies to each other over mutual TLS | **Partly** | No side proxies: the processes speak mutual TLS themselves to `processing` and `auth`; the broker and the cache take a password over TLS; nginx to `web` is plain HTTP inside the machine | R26 |
| SM-DR7 | Rules at the entry | **Met** | nginx |  |
| SM-DR8 | Access to outside resources is restricted | **Partly** | The relay and webhooks check addresses (`PublicAddresses.cs`; SSRF held live, s3); the network rule was not applied | R2 |
| SM-DR9 | The same rules for outside resources | **Met** | Time limits, sizes, TLS |  |
| SM-DR10 | Rules at the exit | **Partly** | See SM-DR8 | R2 |
| SM-DR11 | One identity per service | **Met** | Certificates `odc-web`, `odc-worker` |  |
| SM-DR12 | How the signing certificate is deployed | **Partly** | A self-signed authority with its key on the same machine, readable by root alone (s4 §3) | R21 |
| SM-DR13 | Identity certificates change often | **Not met** | 397 days, by hand | R21 |
| SM-DR14 | Connections are renewed with the certificate | **Partly** | By restarting the container | R21 |
| SM-DR15 | Identity certificates cannot sign | **Met** | `stack-setup.sh:116` makes them with `CA:FALSE`; by reading |  |
| SM-DR16 | A workload proves itself before it gets a certificate | **Not applicable** | Placed by the operator |  |
| SM-DR17 | Names and identities are bound | **Met** | The name is compared; live (s4 §7) |  |
| SM-DR18 | Each service has its own identity | **Partly** | True for mutual TLS and the broker; the cache's accounts share one channel (s4 F4) | R26 |
| SM-DR19 | Authentication rules per service | **Met** | `AllowedClients` |  |
| SM-DR20 | Tokens are signed and carried over TLS | **Met** |  |  |
| SM-DR21 | Refused input is logged | **Met** | With a throttle |  |
| SM-DR22 | Requests are logged | **Met** | One canonical line per request |  |
| SM-DR22 (second) | What a line contains | **Met** | Trace, time, route, result, person |  |
| SM-DR23 | Basic metrics | **Met** | `OdcMetrics` |  |
| SM-DR24 | Traces | **Met** | Continued through the outbox |  |
| SM-DR25 | Data for resilience is kept safely | **Met** | In configuration files under review |  |
| SM-DR26 | Health is checked | **Met** | `/health/live`, `/health/ready` |  |
| SM-DR27 | Cross-origin rules at the edge | **Met** | No other origin is admitted; live (s1, s10) |  |
| SM-DR28 | Administration is protected | **Operator's duty** | Docker and the machine |  |

### 3.3 NIST SP 800-92 (log management)

Text used: SP 800-92, September 2006 ([PDF](https://nvlpubs.nist.gov/nistpubs/Legacy/SP/nistspecialpublication800-92.pdf)), still the final one; revision 1 has been a
draft since October 2023 ([NIST](https://csrc.nist.gov/pubs/sp/800/92/r1/ipd)).

| Section | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 2.3.1 | Many sources, forms and clocks | **Partly** | One form and one trace for the cabinet; clocks are not mentioned | R8 |
| 2.3.2 | Logs are protected | **Met** | The log store cannot be reached by the cabinet; accounts to read and to write are apart (`docs/OBSERVABILITY.md:64-105`). The audit trail is not sent there, by decision |  |
| 2.3.3 | Logs are analysed | **Operator's duty** |  |  |
| 3.1–3.2 | A structure that collects, stores and analyses | **Met** | Fluent Bit and OpenSearch in the `logs` profile; `LogStackSamplesTests`. Not running during the test (s4) |  |
| 3.4 | Correlation of events | **Operator's duty** |  |  |
| 4.1 | Roles are assigned | **Operator's duty** |  |  |
| 4.2 | A policy: what, how long, who | **Operator's duty** | Defaults: files 31 days, table 90 days, store 31 and 14 days |  |
| 4.3 | It can be carried out | **Operator's duty** |  |  |
| 4.4 | The structure is planned for its load | **Partly** | Sizes are given (`docs/STACK.md:231-288`); the growth of the audit trail is not | R19 |
| 5.1.1 | Sources are set up | **Partly** | The cabinet and the proxy yes, PostgreSQL no | R18 |
| 5.1.2 | Storage and disposal | **Met** | Limits by age, size and number; the table is cleaned |  |
| 5.1.3 | Security of logs | **Met** | No secrets and no e-mail addresses found live (s4 Logs, s5); codes masked |  |
| 5.2 | Analysis | **Operator's duty** |  |  |
| 5.3 | Reaction | **Partly** | A table of alerts (`docs/INCIDENT-RESPONSE.md:27-74`) without ready rules | R19 |
| 5.4 | Long-term storage is verified | **Met** | `audit-archive` checks the chain, reads the archive back, then deletes |  |
| 5.5 | Support of the process | **Operator's duty** |  |  |
| 5.6 | Logging is tested | **Partly** | A failing sink is tested; no exercise with the operator | R1 |

### 3.4 NIST SP 800-61 revision 3 (incident response)

Text used: revision 3, April 2025 ([NIST](https://csrc.nist.gov/pubs/sp/800/61/r3/final)), which follows the outcomes of the Cybersecurity
Framework 2.0. Compared with `docs/INCIDENT-RESPONSE.md`. Only the functions Detect, Respond and Recover are judged one by one;
Govern, Identify and Protect repeat sections 1 and 4.

| Outcome | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| DE.CM-01 | Networks are watched | **Operator's duty** |  |  |
| DE.CM-02 | The place is watched | **Operator's duty** |  |  |
| DE.CM-03 | People's activity is watched | **Partly** | Recorded; not watched by a rule | R19 |
| DE.CM-06 | Suppliers' activity is watched | **Operator's duty** |  |  |
| DE.CM-09 | Systems and data are watched | **Met** | Chain, files in cases, signing library, readiness |  |
| DE.AE-02 | Events are analysed | **Operator's duty** | Example queries in the guide (76-84) |  |
| DE.AE-03 | Sources are correlated | **Met** | The trace identifier |  |
| DE.AE-04 | The effect is estimated | **Partly** | Said for each scenario, without a scale of severity | R1 |
| DE.AE-06 | People are told of events | **Partly** | A table says what to do; delivery is the operator's | R19 |
| DE.AE-07 | Threat information is used | **Operator's duty** |  |  |
| DE.AE-08 | Criteria of an incident | **Partly** | Alerts have thresholds; when to declare an incident is not said | R1 |
| RS.MA-01 | The plan is carried out with others | **Partly** | CERT-UA and roles are named, the contacts are blank (8-25) | R1 |
| RS.MA-02 | Reports are sorted | **Partly** | By the table of alerts | R1 |
| RS.MA-03 | Incidents are ranked | **Not met** | No levels of severity | R1 |
| RS.MA-04 | They are escalated | **Partly** | To whom yes, when no | R1 |
| RS.MA-05 | When recovery begins | **Partly** | Scenario Є (221-240), without a criterion | R1 |
| RS.AN-03 | What happened and why | **Met** | А (86-102), the review within a week (272-275) |  |
| RS.AN-06 | Actions are recorded intact | **Met** | Evidence with SHA-256 (95-98) |  |
| RS.AN-07 | Data are collected with their origin | **Met** | As above |  |
| RS.AN-08 | The size is confirmed | **Met** | `audit-verify`, queries by trace and address |  |
| RS.CO-02 | Those concerned are told | **Operator's duty** | Duties of the law are left to a lawyer |  |
| RS.CO-03 | Information is shared | **Operator's duty** |  |  |
| RS.MI-01 | The incident is contained | **Met** | Block, end sessions, suspend an organization, close the cabinet: live parts in s2b §4 |  |
| RS.MI-02 | It is removed | **Met** | Replacing keys and passwords (104-186); the key of the chain cannot be replaced |  |
| RC.RP-01 | Recovery is carried out | **Not met** | Never exercised on a real server | R1 |
| RC.RP-02 | Its actions are chosen and ordered | **Met** | Є gives the order |  |
| RC.RP-03 | Copies are checked before use | **Met** | `restore` reads everything first |  |
| RC.RP-04 | What matters most comes first | **Partly** | The platform before organizations; no priorities among them | R1 |
| RC.RP-05 | Restored things are checked | **Met** | `audit-verify`, readiness |  |
| RC.RP-06 | The end is declared | **Partly** | No criterion | R1 |
| RC.CO-03 | Progress is told | **Met** | Maintenance messages for people (ADR 0011) |  |
| RC.CO-04 | The public is told | **Operator's duty** |  |  |

### 3.5 NIST SSDF, SP 800-218

Text used: version 1.1, February 2022 ([PDF](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-218.pdf)). Version 1.2 was a draft of 17 December 2025
([NIST](https://csrc.nist.gov/pubs/sp/800/218/r1/ipd)); whether it became final was not found. Tasks "moved" in 1.1 are left out. All verdicts are by reading:
no run of GitHub was watched (s11).

| Task | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| PO.1.1 | Requirements for the development environment | **Met** | `docs/DEVELOPMENT.md`, `CONTRIBUTING.md:66-120` |  |
| PO.1.2 | Requirements for the software | **Met** | Threat model, security invariants |  |
| PO.1.3 | They are told to suppliers | **Not applicable** | Open components are taken as they are; no contractor |  |
| PO.2.1 | Roles | **Partly** | One person holds all of them | R22 |
| PO.2.2 | Training | **Operator's duty** | The owner's |  |
| PO.2.3 | Commitment of management | **Operator's duty** | The owner's |  |
| PO.3.1 | Tools are chosen | **Met** | Analyzers, CodeQL, package audits |  |
| PO.3.2 | They are used safely | **Met** | Actions by commit; read-only token by default (`ci.yml:9-10`) |  |
| PO.3.3 | They leave evidence | **Met** | Reports, SARIF, coverage, SBOM |  |
| PO.4.1 | Criteria for checks | **Met** | Coverage minimums (`ci.yml:185-197`), CodeQL gate at 7.0 (544-545) |  |
| PO.4.2 | Information for them is collected | **Met** | As above |  |
| PO.5.1 | Environments are separate | **Met** | Separate jobs, protected environments; that GitHub enforces them is to be verified |  |
| PO.5.2 | Developers' machines are hardened | **Operator's duty** | Secrets lie in user-secrets, which are not encrypted |  |
| PS.1.1 | Code is protected from change | **Partly** | Rules are described; signed commits are not asked for; settings unverified | R7 |
| PS.2.1 | Releases can be verified | **Partly** | Attested and described; no release exists yet, and the stack skips it | R6 |
| PS.3.1 | Releases are archived | **Partly** | Designed; none yet | R7 |
| PS.3.2 | Origin of components is shared | **Partly** | SBOM for the archive, not for images | R5 |
| PW.1.1 | Threat modelling | **Met** | `docs/threat-model.md` |  |
| PW.1.2 | Decisions and risks are recorded | **Met** | ADRs, `docs/OPEN-QUESTIONS.md` |  |
| PW.1.3 | Standard security features are used | **Met** | ASP.NET Core Identity, Data Protection, .NET cryptography; strict readers of its own for PDF, CMS and XML, with tests |  |
| PW.2.1 | The design is reviewed by somebody else | **Partly** | Written reviews in `docs/reviews`; no second person | R22 |
| PW.4.1 | Good components are taken | **Met** | Few, locked |  |
| PW.4.2 | Own components are made well | **Met** | One platform library |  |
| PW.4.4 | Components are checked through their life | **Partly** | Not the system packages of the images | R5 |
| PW.5.1 | Secure coding | **Met** | Warnings are errors; banned APIs |  |
| PW.6.1 | Current build tools | **Met** | `global.json`, the runtime gate |  |
| PW.6.2 | Their features are on | **Met** | Locked, deterministic, reproducible archive (`release.yml:103-111`) |  |
| PW.7.1 | When code is reviewed | **Met** | Every pull request by machine |  |
| PW.7.2 | It is reviewed | **Partly** | No independent person | R22 |
| PW.8.1 | When it is tested | **Met** | Every pull request |  |
| PW.8.2 | It is tested | **Met** | Unit, integration, isolation, end to end; this test |  |
| PW.9.1 | A safe default configuration | **Partly** | Refusals at the start; the malware scan and scheduled backups are off by default | R9 |
| PW.9.2 | It is delivered and described | **Met** | `docs/CONFIGURATION.md` |  |
| RV.1.1 | News of vulnerabilities is collected | **Partly** | Daily for packages; not for system packages | R5 |
| RV.1.2 | The code is examined again | **Met** | CodeQL, reviews |  |
| RV.1.3 | A policy of disclosure | **Met** | `SECURITY.md:37-47` |  |
| RV.2.1 | Each one is analysed | **Met** | `SECURITY.md:18-25`; `accepted.json` with reasons |  |
| RV.2.2 | And answered | **Met** | Terms of 3, 14 and 90 days |  |
| RV.3.1 | Root causes | **Met** | Reviews |  |
| RV.3.2 | Patterns over time | **Met** | The guide's "learned the hard way" |  |
| RV.3.3 | The same flaw elsewhere | **Met** | Reviews search for siblings |  |
| RV.3.4 | The process improves | **Met** | New gates follow findings |  |

### 3.6 SLSA 1.2

Text used: version 1.2 ([build](https://slsa.dev/spec/v1.2/build-requirements), [source](https://slsa.dev/spec/v1.2/source-requirements)).

| Level | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Build L1 | Origin of the build exists | **Met** | `release.yml:148-154`, by design; no release was made yet |  |
| Build L2 | Signed by a hosted platform | **Met** | GitHub's attestation, checked before publishing (164-167); by design |  |
| Build L3 | Builds are isolated, the signing key is out of their reach | **Partly** | The build job has no right to sign (50-116) and no cache; but the attestation is made by a job of the same workflow, not by a reusable one that the author of a tag cannot change (s11, "Suspicions") | R7 |
| Build of the stack's images | Any level | **Not met** | Built on the operator's machine without provenance | R6 |
| Source L1 | Version control | **Met** | Git |  |
| Source L2 | History is kept, with provenance | **Partly** | History yes, if the branch rules are on; no source attestations | R7 |
| Source L3 | Technical controls are always in force | **Partly** | Required checks are described; not verified, no attestation | R7 |
| Source L4 | Two people agree | **Not met** | One maintainer | R22 |

## 4. ISO/IEC 27001:2022, Annex A

The standard itself is sold and was not read. Numbers and subjects are those of public summaries of Annex A
([overview](https://isms.online/iso-27001/annex-a)); the paraphrases are mine. A certificate is given to an organization's management system,
never to a product: "Met" means that the product gives what the control needs from it.

| Control | In short | Verdict | What the product gives, and evidence | What remains | Remedy |
|---|---|---|---|---|---|
| A.5.15 Access control | Rules of access | **Met** | Roles and permissions per position; live (s6) | Writing the rules |  |
| A.5.16 Identity management | The life of an identity | **Partly** | Accounts, SCIM, blocking; nothing notices unused accounts | Joiners, movers, leavers | R23 |
| A.5.17 Authentication information | Secrets of sign-in | **Met** | No handed-out passwords; live (s2, s2b) | Teaching people |  |
| A.5.18 Access rights | Given, reviewed, taken away | **Partly** | Leaving an organization ends rights (live, s7); no review report | The review itself | R23 |
| A.5.23 Cloud services | Rules for them | **Operator's duty** | S3 storage gets only encrypted files | Agreements, place of the data |  |
| A.5.24 Incident planning | Prepared | **Partly** | `docs/INCIDENT-RESPONSE.md` | Contacts, exercise | R1 |
| A.5.25 Assessing events | Is it an incident | **Partly** | A table of alerts, no levels | The decision | R1 |
| A.5.26 Response | By the plan | **Met** | Scenarios with commands | Carrying them out |  |
| A.5.27 Learning | From incidents | **Operator's duty** | A review within a week is asked for |  |  |
| A.5.28 Evidence | Collected soundly | **Met** | Chained trail, SHA-256 of evidence | Its legal weight |  |
| A.5.33 Records | Protected from loss and forgery | **Partly** | Cases, holds, destruction acts, integrity checks; copies can be deleted by `web` | Retention periods | R3 |
| A.5.34 Privacy | Personal data | **Partly** | Erasure, masking, retention of appeals; no templates and gaps of erasure | Lawful grounds, notices | R10, R12 |
| A.8.1 End-point devices | Protected | **Operator's duty** | Keys stay in the browser | Workstations, key files |  |
| A.8.2 Privileged rights | Few, controlled | **Met** | Step-up, the last administrator is protected; live | Who holds them |  |
| A.8.3 Access to information | Restricted | **Met** | Live (s6, s7) |  |  |
| A.8.4 Source code | Protected | **Partly** | Described settings, not verified (s11) |  | R7 |
| A.8.5 Secure sign-in | Strong | **Met** | Second factor for all, passkeys; live |  |  |
| A.8.6 Capacity | Watched | **Partly** | Sizes, quotas, connection budget; no forecast of the trail's growth | Monitoring | R19 |
| A.8.7 Malware | Protection | **Partly** | clamd live (s3b), off by default | Turning it on | R9 |
| A.8.8 Technical vulnerabilities | Managed | **Partly** | Daily checks of packages, not of images | Updates in time | R5 |
| A.8.9 Configuration | Managed | **Met** | Samples under tests, refusals at the start | Own settings |  |
| A.8.10 Deletion of information | When no longer needed | **Partly** | `anonymize-account`, destruction, retention; remains in copies and free text | Life of the copies | R12 |
| A.8.11 Masking | By need | **Met** | Taxpayer numbers, secrets in the trail; live (s5) |  |  |
| A.8.12 Leakage | Prevented | **Partly** | Exports are audited, addresses restricted; the firewall was not applied; no content rules | Rules for staff | R2 |
| A.8.13 Backup | Made and tested | **Partly** | Encrypted copies, off by default, restore never exercised for real | Off-machine copy, trials | R1 |
| A.8.14 Redundancy | Enough of it | **Partly** | Processes can be several; database, storage and machine are single in the stack | A second machine | R20 |
| A.8.15 Logging | Events are recorded | **Partly** | The cabinet: met, live; PostgreSQL not | Reviewing | R18 |
| A.8.16 Monitoring | Anomalies are noticed | **Partly** | Signals without rules | Watching | R19 |
| A.8.17 Clock synchronization | One source of time | **Not met** | Neither guided nor checked | Time service | R8 |
| A.8.18 Privileged utilities | Restricted | **Met** | Operator commands refuse root (live, s4 §11), are audited | Shell access |  |
| A.8.19 Installing software | Controlled | **Partly** | Verified release for systemd; an unattested build for the stack | Approving updates | R6 |
| A.8.20 Networks | Secured | **Partly** | Inside: live. Outside: R2 | The organization's network | R2 |
| A.8.21 Network services | Their security is defined | **Met** | Ports and protocols are listed | Providers |  |
| A.8.22 Separation | Of networks | **Met** | Live (s4 §2) |  |  |
| A.8.23 Web filtering | Of outside sites | **Operator's duty** |  | For workstations |  |
| A.8.24 Cryptography | Rules and keys | **Partly** | Sound algorithms; the chain's key has no replacement, certificates end unnoticed | National requirements | R21 |
| A.8.25 Secure life cycle | Of development | **Met** | Section 3.5 |  |  |
| A.8.26 Application requirements | Defined | **Met** | Threat model, `docs/SECURITY-DESIGN.md` |  |  |
| A.8.27 Secure architecture | Principles | **Met** | ADRs, architecture tests |  |  |
| A.8.28 Secure coding | Applied | **Met** | Analyzers, reviews |  |  |
| A.8.29 Security testing | Before use | **Met** | CI and this test | A test after deployment |  |
| A.8.30 Outsourced development | Supervised | **Operator's duty** | The owner of an installation supervises its supplier |  |  |
| A.8.31 Separate environments | Development, test, production | **Met** | Separate settings; the start warns of demo accounts (staged) | A test installation |  |
| A.8.32 Change management | Controlled | **Met** | Pull requests, gates | Approving updates |  |
| A.8.33 Test information | Protected | **Met** | Real signature samples only encrypted, for trusted runs |  |  |
| A.8.34 Tests of the audit | Without harm | **Met** | This test ran on a separate stack with demo data | Later audits |  |

## 5. Electronic signatures

The ETSI documents serve here only as technical baselines. Nothing below says, or suggests saying, that a signature is recognized or
qualified in the European Union. Signatures made with file keys are advanced signatures based on a qualified certificate
(УЕП), and the interface says so in its main places.

A limit for the whole section: nobody signed in a route, since that needs a qualified key. s9 sent self-signed and broken files; the
second pass, s9b, sent the repository's genuine samples (198 files, all ДСТУ 4145) and altered copies of them, but only through the
import of documents, which runs the verifier's readers and the manufacturer's library and not the rules of a route. What concerns a
signature added to a route is therefore by reading, supported by the repository's tests on real samples (`SignatureSampleTests`, run in
CI, not by me).

### 5.1 ETSI EN 319 102-1 (validation)

Version: V1.4.1, June 2024. I confirmed the version and its general structure; the paraphrases follow the known building blocks
of the algorithm, without clause numbers.

| Block | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Format | The container is read strictly | **Met** | Broken and hostile files refused live (s9); bytes after a CMS object were accepted (S9-01), the repair is staged |  |
| Signing certificate | The signature names its certificate | **Met** | `CmsSignedAttributes.cs`; live: a CMS without that attribute was refused (s9) |  |
| Certificate chain | To a trusted authority | **Met** | `QualifiedCertificateTrust.cs`, list pinned and approved by the operator; live: a self-signed one is "indeterminate", never valid |  |
| Revocation | Asked and fresh | **Met** | An own OCSP request with nonce, a list of the last day otherwise (`CertificateStatus.cs:40-51`). By reading |  |
| Cryptographic check | The signature over the very bytes | **Met** | .NET for ECDSA and RSA, the national library for ДСТУ; live: other bytes refused |  |
| Algorithms | Only sound ones, by date | **Partly** | A fixed list: SHA-2, RSA from 2,048 bits (`SignatureAlgorithms.cs:25`). The code itself notes that 3,000 bits are advised after 2028; no date is built in | R14 |
| Acceptance rules | Purpose, person, level | **Met** | Usage, taxpayer number, level read from the signature (`SignatureLevels.cs:62-93`) |  |
| Signing time | Proven by a stamp, else limited | **Met** | A verified stamp first; the claimed time only within ten minutes of the receipt |  |
| Time-stamps | Token, authority, imprint | **Met** | `TimeStampTokens.cs`, `HostilePdfTests`. By reading |  |
| Long-term data | Used as a proof of existence | **Partly** | The protocol shows evidence of the day of signing and judges nothing anew; validation far in the future rests on copies (5.4) | R14 |
| Archive time-stamps | The imprint covers the archive | **Partly** | For CAdES copies and PDF yes; for B-LTA of other forms the authority and token are checked, not the imprint (`docs/threat-model.md:568`) | R14 |
| Three results | Valid, invalid, cannot be decided | **Met** | Import has those verdicts (`ImportVerdict.cs`); a route accepts only valid ones |  |
| Honest report | Says what was checked and what not | **Met** | `GetDocumentVerificationHandler.cs` reads stored evidence and says when the source of the time is unknown |  |

### 5.2 Baseline profiles

Versions as established by the repository's research of 26 December 2026: EN 319 122-1 V1.3.1, EN 319 132-1 V1.3.1, EN 319 142-1 V1.2.1,
EN 319 162-1 V1.1.1. I did not confirm the last one again.

| Profile | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| CAdES B-B | Signed attributes, signing certificate | **Met** | Level `BES`; exactly one of each attribute is demanded |  |
| CAdES B-T | A signature time-stamp | **Met** | Level `T` |  |
| CAdES B-LT | Validation data inside | **Partly** | The default `XL-CSK` is the national long form; it holds attributes that the baseline does not allow, so it must not be called B-LT. The product calls it by its own name | R14 |
| CAdES B-LTA | An archive time-stamp | **Not met** | Not claimed: copies get a level of their own, `E-A` (`CadesArchiveStamp.cs`) | R14 |
| XAdES B-B | Signed properties | **Met** | `XadesSignature.cs:404-483` |  |
| XAdES B-T | A time-stamp | **Met** | As above |  |
| XAdES B-LT | Validation data | **Met** | The default for XAdES |  |
| XAdES B-LTA | An archive time-stamp | **Partly** | Made by the signing library; its imprint is not verified | R14 |
| PAdES B-B | The dictionary covers the file | **Met** | `PdfIncrement.cs:67-80` |  |
| PAdES B-T | A time-stamp | **Met** |  |  |
| PAdES B-LT | `/DSS` | **Met** | `PdfIncrement.cs:89-183` |  |
| PAdES B-LTA | A document time-stamp | **Met** | The token and the covered bytes are checked (`CheckLongTerm`, line 107) |  |
| ASiC-S | One file | **Met** | `AsicEntries.cs` |  |
| ASiC-E | Several files with a manifest | **Met** | `AsicMetadata.cs`, `PackageManifest.cs`: nothing unsigned may lie inside |  |

### 5.3 RFC 3161 and RFC 4998

| Text | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| RFC 3161, the token | Signature, imprint, nonce, purpose of the certificate | **Met** | `TimeStampTokens.cs`. A certificate named byte for byte in the trust list may have a purpose that is not marked critical, a stated exception |  |
| RFC 3161, asking | Requests to an authority | **Partly** | Tried only with the authority of the tests | R14 |
| RFC 4998, tree and stamp | A record for many files | **Met** | `EvidenceTree.cs`, `EvidenceRecordTests` |  |
| RFC 4998, renewal | Before the stamp ages | **Met** | `EvidenceSchedule.cs`; its health check warns. By reading |  |
| RFC 4998, exchange | Another program can check it | **Not met** | Never compared with an independent verifier (`docs/OPEN-QUESTIONS.md`, "Номенклатура справ") | R14 |

### 5.4 Long-term preservation, in the spirit of ETSI TS 119 511 and 119 512

These describe a trust service provider's preservation service. The cabinet is none and must not be called one (Law 2155-VIII, art. 28).

| Purpose | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Aim is stated | What is preserved and what not | **Met** | Records prove existence, copies extend verifiability; the texts keep these apart |  |
| Extending signatures | Validation data and new stamps in time | **Partly** | PDF and CAdES copies only, off by default; none for XAdES, ASiC and ДСТУ stamps | R14 |
| Original unchanged | The signed file stays | **Met** | Copies stand beside it; `LongTermCopyTests` |  |
| Watching algorithms | Reaction to weak ones | **Partly** | Renewal follows certificates; no list of algorithm end dates | R14 |
| Export | Evidence can be taken out | **Met** | The inventory and the record can be downloaded |  |
| A provider's duties | Policy, audit, supervision | **Not applicable** | Not a provider |  |

### 5.5 Published attacks on PDF and XML signatures

Sources: [pdf-insecurity.org](https://pdf-insecurity.org/) for the PDF attacks (2019 to 2021). s9 found no way past by reading and could not
try any of these live, since each needs a genuinely signed file.

| Attack | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Universal signature forgery | The signature's own fields are broken | **Met** | The byte range and contents are parsed strictly; an unreadable file is refused |  |
| Incremental saving | Content added after signing | **Met** | `PdfIncrement` admits only listed changes; `PdfIncrementTests`, `PdfParityTests` |  |
| Signature wrapping (PDF) | Signed bytes are moved aside | **Met** | The range must begin at 0 and leave out exactly the contents |  |
| Shadow: hide | A layer hides what was signed | **Partly** | Later changes are refused. Trickery already inside the file **before** the first signature is only partly visible: the signer sees the file in the cabinet's own viewer, and layers are not reported | R17 |
| Shadow: replace | Fonts or fields are replaced later | **Met** | Fields, resources and pages may not change |  |
| Shadow: hide and replace | A second hidden document is switched on | **Met** | A new root, freed or redefined objects are refused (`PdfUpdate.cs:183`) |  |
| Evil annotation | A visible annotation after signing | **Met** | Only invisible signature widgets |  |
| Sneaky signature | A signature draws over the page | **Met** | A widget must have no appearance |  |
| Readers disagree | Two programs show different things | **Met** | Strict reading on the server and in the browser; no list of such differences can be proven complete |  |
| XML signature wrapping | The signed element is moved | **Met** | An identifier belongs to exactly one element; references only to the signed files (`XadesSignature.cs:404-439, 542`) |  |
| XML entities and bombs |  | **Met** | Refused live in 52 to 86 ms (s9) |  |
| ZIP oddities | Double or strange names | **Partly** | Refused by `SafeZip.cs`; not tried live. An archive of 300 KB cost 18 seconds (S9-02) | R27 |

### 5.6 The Ukrainian framework

The official site (zakon.rada.gov.ua) gave automated reading an empty page, so the acts were read in copies at iplex.com.ua. The edition is
named each time. **Before anybody relies on an article, compare it with the official text.** Whether and how these acts bind a
deploying organization is a question for its lawyer.

**Naming.** The Law 2155-VIII was called «Про електронні довірчі послуги» until the Law 2801-IX of 1 December 2022 renamed it
«Про електронну ідентифікацію та електронні довірчі послуги» (On electronic identification and electronic trust services). It replaced
«Про електронний цифровий підпис» (On the electronic digital signature); texts that say ЕЦП are out of date.

**Закон № 2155-VIII**, edition of 18 December 2024.

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 1 ч. 1 п. 27, 59 | A qualified signature needs a qualified device; the other kind is advanced, on a qualified certificate | **Partly** | The main texts are right (`SigningSupport.tsx:210-211`, manual `signing-keys.tsx:62-66`). Five places still speak of a "qualified signature" or its key | R15 |
| 2 ч. 1 абз. 2 | The law does not extend to systems with service information or state secrets, nor to those of a defined circle on a contract for internal needs | **Operator's duty** | Decides whether much of this section applies: the organization's lawyer |  |
| 17 ч. 6 | Notarized or registered transactions only by qualified services | **Operator's duty** | The cabinet does not know a document's legal kind; the organization must not sign such ones with a file key |  |
| 17 ч. 7 | A signature is not denied only for being electronic or not qualified | **Met** | Texts promise nothing beyond that |  |
| 17 ч. 8 | Public bodies accept every qualified provider | **Met** | The trust list holds all of them; none is preferred |  |
| 18 ч. 2 | Conditions of confirming a signature | **Met** | Certificate, chain, state, purpose, person, integrity |  |
| 18 ч. 3 | The correct result and visible problems | **Met** | Error codes with reasons; three results at import |  |
| 18 ч. 4 | A qualified validation service only by a qualified provider | **Met** | The product never calls its check that. It must stay so |  |
| 18 ч. 6 | A qualified signature equals a handwritten one | **Operator's duty** | Not true by itself of a file-key signature; the organization decides what it accepts |  |
| 26 ч. 1, 2 | A qualified time-stamp is presumed exact | **Met** | The default levels carry one, and the protocol names its source |  |
| 26 ч. 4 | It is mandatory for permanent storage of data | **Partly** | Present at signing by default; whether renewed stamps are demanded is an open legal question | R16 |
| 28 | Preservation as a service only by a qualified provider | **Met** | Not offered or claimed |  |

**Закон № 851-IV** «Про електронні документи та електронний документообіг» (On electronic documents and electronic document flow), edition of
1 January 2024.

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 5 | A document has its mandatory requisites | **Partly** | Number, day, unit and author are kept; missing requisites are only hinted at, by lists that a lawyer has not reviewed | R16 |
| 6 | A signature completes it | **Met** | Status "signed" only after a signature; an approval gives "approved" |  |
| 7 | Copies with the same signature are all originals | **Met** | The signed file can be downloaded; the printed sheet is not called an original |  |
| 8 | Force and admissibility | **Met** | No promise in the texts |  |
| 9–11 | Flow, sending, receiving | **Met** | Moments of sending and signing are kept |  |
| 12 | Integrity is checked | **Met** | SHA-256 and the signature |  |
| 13 ч. 1–6 | Kept as long as on paper, readable, whole, with origin and time | **Partly** | Cases, checks, records; a loss of the disk is covered only by the operator's copies | R1 |
| 14 | Subjects of the flow follow the law | **Operator's duty** |  |  |
| 15 | Information with limited access is protected | **Operator's duty** | Section 8 |  |
| 16 | Rights and duties | **Operator's duty** |  |  |

**Постанова КМУ № 1298** of 12 December 2023 (requirements for advanced signatures on qualified certificates), edition of 5 June 2024. Its
scope repeats the exception of art. 2 of the law.

| Point | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Formats | XML, CMS, PDF, containers; levels B-B to B-LTA | **Partly** | All forms are there. The default CAdES level is not one of the named levels (5.2) | R14 |
| 4 | Conditions of validity as in art. 18 | **Met** | See above |  |
| 5 | The tool checks for free, is named in the document or container, lists its conditions, gives the right result | **Partly** | Checks and reasons yes; whether the library writes its name into each form was not checked | R15 |
| 6 | Verification and confirmation are carried out by qualified providers | **Operator's duty** | How this touches the cabinet's own check is for the lawyer. The check must not be shown as the official one |  |
| 7 | The signer does not sign when the certificate is invalid or its state unknown | **Met** | The state is asked by the browser's library and by the server, which refuses `certificate_status_unknown` |  |
| 8 | Systems with such software have КСЗІ or a certified management system | **Operator's duty** | Where the act applies; section 8 |  |

**Постанова КМУ № 764** of 28 June 2024 (requirements for providers), edition of 1 September 2026, and **№ 798** of 1 August 2023 (public bodies).

| Point | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 764 п. 1 | Speaks to providers | **Not applicable** | The cabinet is none |  |
| 764 п. 88–90 | Time-stamps by the national adoption of the ETSI standards | **Met** | Stamps are taken only from listed authorities |  |
| 764 п. 105 | ДСТУ 4145-2002 with ДСТУ 7564:2014, and algorithms of TS 119 312 | **Met** | Checked by the library `IitSignatureVerifier`; keys with ГОСТ 34.311 also still pass, as old ones exist |  |
| 798 п. 5, 6 | Records of signers, revocation within a day | **Operator's duty** | For public bodies |  |
| 798 п. 9 | A qualified time-stamp with a qualified signature | **Met** | The default levels have one; an author can choose a level without it |  |
| 798 п. 3–4 | When a public body may use the advanced signature | **Operator's duty** | Its lawyer |  |

**National algorithms.** ДСТУ 4145 (signature) and ДСТУ 7564 (hash) are supported through the manufacturer's library, pinned by SHA-256. By
reading and by the repository's tests, and live through the import of genuine samples and of altered copies of them (s9b: every
genuine one verified, no altered one reached the line of its original); signing with them was not tried, since that needs a real key
(R17).

## 6. Records management

Read in copies at iplex.com.ua; of № 55 and № 1000/5 the last parts (about 78,000 and 105,000 characters) were **not** read. All verdicts are by
reading: destruction and annulment were not exercised live (s8). "Met" means that the product can do it, not that an
organization's records are in order.

### 6.1 Постанова КМУ № 55 of 17 January 2018

«Деякі питання документування управлінської діяльності» (Some questions of documenting administrative activity) with its typical
instruction; amendments seen up to № 1188 of 25 September 2025. It binds executive bodies and organizations under them; others use it as a model.

| Points of the instruction | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 2, 11–12, 53–54, 82–83 | Electronic by default; signature, seal, time-stamp | **Met** | Routes with signatures and the organization's seal |  |
| 7, 10–16, 22–28 | Exchange through СЕВ ОВВ (the system of interaction of executive bodies) | **Not met** | Not built, by decision (`docs/COMPETITIVE-ANALYSIS.md:73, 285`). A body bound to it cannot use the cabinet alone, and nobody may say otherwise | R30 |
| 17–21 | Receiving and first review | **Met** | Incoming documents, import with a check of signatures |  |
| 38–46, 55, 84 | Registration once, on the day | **Met** | Journals without gaps, a warning of duplicates |  |
| 62–73 | Resolutions | **Met** | Responsible person, term, reports; signed statements |  |
| 80–96, 100 | Drafting, approval, acquaintance | **Met** | Templates, stages, rounds |  |
| 101–128 | Forms of the texts | **Partly** | Letterheads and packs are helps, stated as not approved forms | R16 |
| 162–173 | Control of terms; a term on a day off moves to the next working day (171) | **Partly** | Terms, reasons and reminders yes. A term given as a date is not moved; one in working days never ends on a day off | R16 |
| 174–175 | Taken off control after a check | **Met** | The author accepts; a reason is demanded |  |
| 180–189 | Nomenclature of cases | **Met** | Cases, periods, the next year's list |  |
| 190–194 | Forming cases | **Met** | Only completed documents |  |
| 195–199 | Storage | **Met** | Integrity checks, holds |  |
| 185, 201–205 | Appraisal by an expert commission | **Partly** | One expert stands for the commission; its minutes are not kept | R13 |
| 206 | Destruction by the head's decision | **Met** | `DestructionAct.cs:107-236` |  |
| 207–217 | Transfer to an archive | **Not met** | A case can be marked as transferred; no package for the archive is made | R30 |

### 6.2 Наказ Мін'юсту № 1000/5 of 18 June 2015

«Правила організації діловодства та архівного зберігання документів…» (Rules of records management and archival storage), edition of
4 April 2026. They apply whatever the form of ownership.

| Place | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Розд. IV гл. 1 | Nomenclature: made yearly, with periods and articles | **Met** | Index, title, period, article |  |
| Розд. V гл. 1 п. 2–6 | An expert commission; archival bodies agree for documents of the НАФ (National Archival Fund) and personnel | **Not met** | No such step or mark in the product | R13 |
| Розд. V гл. 2 п. 2–5 | Period from 1 January after closing | **Met** | `CaseRetention.cs`, `DestructionActTests` |  |
| Розд. V гл. 3 п. 1 | An act in the form of the annex | **Partly** | The contents are kept; the form of the annex is not printed | R13 |
| Гл. 3 п. 2 | Only periods that ended before 1 January of the act's year | **Met** | The last day is 31 December; an act is possible after it |  |
| Гл. 3 п. 3–4 | Agreement of the ЕПК (expert commission of an archive) first | **Not met** | As above; a person must hold the act back | R13 |
| Гл. 3 п. 5 | Tax and financial papers after an inspection | **Operator's duty** | A legal hold is the tool for it |  |
| Гл. 3 п. 6, 8 | The head approves, then it is destroyed for good | **Partly** | Order kept, files deleted; the documents remain in older backups until those expire | R12 |

### 6.3 Other acts

| Act | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Наказ № 578/5 of 12 April 2012, list of typical documents with periods | Periods come from the list | **Operator's duty** | The list's text could not be read; the product stores a period and an article and offers no list |  |
| Наказ № 1886/5, electronic archive | Conversion and transfer | **Not met** | No package; known from the repository's research only | R30 |
| ДСТУ 4163:2020, layout of documents | Requisites of organizational documents | **Partly** | Letterheads follow its scheme and say they are not approved; the standard itself was not read | R16 |

### 6.4 Закон № 393/96-ВР «Про звернення громадян» (On citizens' appeals)

Edition of 27 June 2026, compared with `Appeals/Domain/AppealDeadlines.cs` (tests `AppealDeadlineTests`, `AppealReturnTests`).

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 5 | An appeal drawn up wrongly goes back within 10 days | **Met** | Line 67 |  |
| 7 | Forwarded within 5 days | **Met** | Line 47 |  |
| 8 | Anonymous, repeated, late | **Met** | Set aside with a reason; whether one without a signature is anonymous is for the lawyer |  |
| 14–15, 17 | Review, answer, complaints | **Met** | An executor, an answer as a signed document |  |
| 20 | One month; 15 days when simple; 45 at most | **Met** | Lines 32, 37, 42; counted from the receipt |  |
| Statistics | State reporting | **Not met** | The report says that it does not replace the state form | R16 |

### 6.5 Закон № 2939-VI «Про доступ до публічної інформації» (On access to public information)

Edition of 8 August 2025.

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 14, 18 | Registration and publishing | **Operator's duty** | A journal of its own exists; no public form |  |
| 19 ч. 5 | The request's contents | **Met** | Kept as entered |  |
| 20 ч. 1 | 5 working days | **Met** | Line 52; without the holidays entered the term comes too early, never late |  |
| 20 ч. 2–3 | 48 hours when life or freedom is at stake | **Met** | Line 57 |  |
| 20 ч. 4 | Up to 20 working days with a written notice within 5 | **Met** | Lines 62, 145; extended once |  |
| 21–23 | Cost, refusal, complaint | **Partly** | A refusal can be given; its mandatory contents are not checked | R16 |

**The system must not claim**: approved forms, compliance with these acts, exchange with СЕВ ОВВ, archival storage as a service, a
document's destruction in copies that the operator still keeps.

## 7. Personal data

The deploying organization decides why and how data are processed; it is the owner of the data in the sense of the law. The product only
helps it. The GDPR is used as a reference; whether it binds an organization depends on whom it serves and where.

### 7.1 Закон № 2297-VI «Про захист персональних даних» (On the protection of personal data)

Edition of 14 June 2025, read in a copy. The reform (draft № 8153) passed the first reading on 20 November 2024; a second one was not confirmed. The
draft would bring, among other things, a term of 72 hours for telling of a breach.

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 6 | A stated purpose, no more than needed, no longer than needed | **Partly** | Few fields per person; purposes and periods are not listed in one place | R10 |
| 7 | Sensitive kinds of data | **Operator's duty** | Appeals and documents may hold them |  |
| 8 ч. 2 | Rights of the person | **Partly** | They see and correct their profile; no collected copy of everything about one person | R10 |
| 9 | Telling the Ombudsman of risky processing | **Operator's duty** | Depends on the kinds of data |  |
| 10 | Use by employees within their duties | **Met** | Permissions; live (s6) |  |
| 12 ч. 2 | The person is told at the collection | **Not met** | No notice in the product and no place for the organization's text | R10 |
| 14, 16 | Passing on to others | **Operator's duty** | Exports and webhooks are audited |  |
| 15 ч. 2 | Deletion when the ground is gone | **Partly** | See 7.4 | R12 |
| 17 | Changes are told to receivers | **Operator's duty** |  |  |
| 24 | Protection; a responsible person where demanded | **Operator's duty** | Technical part: section 1 |  |
| 29 | Passing abroad | **Operator's duty** | Push services, Telegram and outside storage may lie abroad; all are off by default |  |

### 7.2 Типовий порядок обробки персональних даних (Typical procedure)

Order of the Ombudsman № 1/02-14 of 8 January 2014, read in a copy.

| Point | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 2.9 | A notice | **Not met** | As art. 12 | R10 |
| 2.10 | Kept no longer than needed | **Partly** | As art. 6 | R10 |
| 2.16 | Deletion cannot be undone | **Partly** | Backups keep the data until they expire | R12 |
| 3.4–3.6 | Rules, a register of employees, least access | **Operator's duty** | Roles and the list of people help |  |
| 3.7–3.10 | Written undertakings; leavers lose access | **Operator's duty** | Removing the last position ends access at once |  |
| 3.11 | Who collected, changed, **viewed**, passed on or deleted, when and why; kept a year after its year | **Partly** | Changes, exports, downloads, opened documents and evidence yes. Opening a person's card, a counterparty or an appeal leaves no entry (`AuditActions.cs`) | R11 |
| 3.13–3.18 | Technical means, a responsible person | **Operator's duty** |  |  |

### 7.3 GDPR, Regulation (EU) 2016/679, as a reference

Read at [gdpr-info.eu](https://gdpr-info.eu/).

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 5(1)(a) | Lawful and open | **Operator's duty** | A notice is missing (7.1) |  |
| 5(1)(b) | For its purpose | **Operator's duty** |  |  |
| 5(1)(c) | No more than needed | **Met** | No birthday, home address or document number of employees; the photo is mandatory, which the organization must be able to justify |  |
| 5(1)(d) | Correct | **Met** | Profiles are changed and copied everywhere |  |
| 5(1)(e) | No longer than needed | **Partly** | 7.4 | R10 |
| 5(1)(f) | Safe | **Met** | Section 1; open gaps there |  |
| 5(2) | It can be shown | **Partly** | A chained trail; no templates of documents | R10 |
| 17 | Erasure | **Partly** | `anonymize-account`; exceptions for claims and legal duties explain what stays | R12 |
| 25(1) | Protection by design | **Met** | Masking, encryption, isolation |  |
| 25(2) | And by default | **Met** | Outside channels are off; the public page shows names of signers only by a code that a member makes |  |
| 30 | Records of processing | **Not met** | No template or list; the exception for small organizations is narrow | R10 |
| 32(1)(a) | Encryption | **Partly** | Files yes, databases by the disk | R24 |
| 32(1)(b) | Lasting confidentiality, integrity, availability | **Partly** | One machine | R20 |
| 32(1)(c) | Restoring in time | **Partly** | Not exercised | R1 |
| 32(1)(d) | Regular tests | **Met** | This test, CI |  |
| 33 | Telling the authority within 72 hours | **Operator's duty** | The guide collects evidence and names no term for the lawyer to fill in |  |
| 34 | Telling the people | **Operator's duty** | No tool for a message to all whose data leaked; mail by hand |  |

### 7.4 Kinds of data: is the purpose defensible

| Data | Purpose and period | Verdict | What the organization should write down | Remedy |
|---|---|---|---|---|
| Taxpayer numbers of employees | They bind a certificate to a person: a name alone would not do. Kept while the account lives; masked from most | **Met** | The ground for processing; why no other identifier fits |  |
| Signed statements about the number | Evidence that its owner bound it. Kept after anonymization | **Partly** | A period: today they stay for ever | R10 |
| Signatures and certificates in documents | Part of the document; its period | **Met** | The nomenclature of cases |  |
| Audit trail with addresses and browsers | Security and evidence. No end by itself | **Partly** | A period and who reads it; `audit-archive` only moves it | R10 |
| Logs | 31 and 90 days; no e-mail addresses | **Met** | The same periods in the organization's policy |  |
| Appeals | Five years after closing, then erased by hand or by itself | **Partly** | The period (list № 578/5, art. 82), documents linked with the appeal | R12 |
| Contacts of counterparties | For contracts | **Partly** | When they are removed: `anonymize-account` leaves them | R12 |
| Texts read from files | Search. Unencrypted in the database, gone with the file | **Partly** | That they exist | R24 |
| Photos with hidden data | HEIC files keep the place where they were taken (s3b, by reading) | **Partly** |  | R32 |
| Backups | Up to six months by the default rule | **Partly** | Their period in each answer on erasure | R12 |

## 8. Protection of state information

**This is orientation, not certification.** Neither the product nor this report proves conformity with these acts. Which of them applies depends on
who owns the information (the state or not), whether the law demands its protection, and whether the organization is a public body.

### 8.1 Закон № 80/94-ВР «Про захист інформації в інформаційно-комунікаційних системах»

(On the protection of information in information and communication systems), edition of 20 April 2025, read in a copy.

| Article | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| 8, first part | The owner of the information sets the conditions | **Operator's duty** |  |  |
| 8, second part | State resources and information protected by law, in systems of public bodies and state enterprises: an authorized system, or a certificate of conformity to a security standard | **Operator's duty** | The act does not name ISO 27001; which standard fits is for the assessor. State secrets are outside the certificate way |  |
| 8, means of protection | Cryptographic and technical means with a positive expert opinion or proof of conformity | **Operator's duty** | The signing library is a separate product: ask its maker. .NET cryptography, which encrypts files and sessions, has no Ukrainian expert opinion known to me |  |
| 8, backups | Encrypted, on separate media | **Partly** | Encrypted yes; separate media by the operator, and the stack keeps them beside the data | R3 |
| 8, place | No elements in occupied territory or an aggressor state | **Operator's duty** | Hosting, storage, outside services |  |
| 9 | A responsible unit; telling of unauthorized actions | **Operator's duty** | `docs/INCIDENT-RESPONSE.md` names CERT-UA |  |

### 8.2 Authorization by security profiles

Постанова КМУ № 712 of 18 June 2025, edition of 21 April 2026, read in a copy. It replaces the building of a КСЗІ (complex system of
information protection) by a choice of measures from profiles; systems begun under the old rules may be finished so.

| Subject | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Target profile | The owner approves one | **Operator's duty** | Sections 1 to 4 of this report can serve as a draft |  |
| Assessment | Qualified assessors | **Operator's duty** |  |  |
| Yearly plan and changes | Again after a change of the profile | **Operator's duty** | Releases should list changes that matter for security |  |
| Material for the assessor | Architecture, threats, measures, tests | **Met** | `docs/ARCHITECTURE.md`, `docs/threat-model.md`, `docs/reviews` |  |

### 8.3 НД ТЗІ 2.5-004-99 in brief

The text could not be opened, and I did not confirm that it is still used in 2026. From general knowledge of its classes only:

| Class | In short | Verdict | What the product has | Remedy |
|---|---|---|---|---|
| Confidentiality | Access by the owner and by the administrator, reuse of objects, exchange | **Partly** | Roles and isolation; databases unencrypted by themselves | R24 |
| Integrity | Access, rollback, exchange | **Met** | Signatures, SHA-256, transactions |  |
| Availability | Quotas, resistance to failure, hot replacement, recovery | **Partly** | Quotas and restarts; single machine | R20 |
| Accountability | Registration, sign-in, trusted path, separate duties, self-tests | **Met** | The chained trail, second factor |  |
| Assurance | Levels Г-1 to Г-7 | **Operator's duty** | Only an expert evaluation gives one |  |

## 9. Resilience and continuity

ISO 22301 is a paid standard and was not read; its idea is applied with NIST's CP family (section 1.4).

### 9.1 What the guides allow

| Case | Most data lost (RPO) | Time to work again (RTO) | Basis |
|---|---|---|---|
| A process or container dies | None saved is lost | About 16 seconds for `web` | Measured earlier on the stack (`docs/STACK.md:307-360`); s4 did not repeat it |
| Docker restarts | None | About 49 seconds | As above |
| Broker, cache, `processing`, clamd, `auth` are away | None | Work goes on in part, with 503 and `Retry-After` where that service is needed | As above; without `auth`, people work on for up to five minutes |
| The database is damaged, daily copies are on | Up to a day | **Unknown**: never measured | `docs/ORGANIZATION-DATABASES.md:85-98` |
| As above, with an archive of WAL set up by the operator | About a minute | **Unknown** | `docs/DEPLOYMENT.md:231` |
| The machine is lost, with copies elsewhere | As the last copy taken away | **Unknown** | `docs/STACK.md:161-166` |
| The machine is lost, with the stack's defaults | **Everything** | None | The schedule is off, and copies lie on the same machine |
| The Data Protection certificate is lost | Files and sealed values cannot be opened | None | The certificate must be kept apart from the copies |

### 9.2 Continuity, point by point

| Subject | In short | Verdict | Evidence and reason | Remedy |
|---|---|---|---|---|
| Effect of an outage | What an hour or a day costs | **Operator's duty** |  |  |
| Targets | RPO and RTO are chosen | **Operator's duty** | 9.1 gives what is possible |  |
| Plan of recovery | Steps in order | **Met** | `docs/INCIDENT-RESPONSE.md:221-240` |  |
| Copies | Regular, whole, encrypted | **Partly** | Off by default; the health check stays healthy while the schedule is off (`BackupHealthCheck.cs:23`) | R1 |
| Copies elsewhere | Off the machine, append-only | **Operator's duty** | Demanded by the guide, not checked by the product |  |
| Exercise of a restore | On another machine, timed | **Not met** | Never done | R1 |
| Single database | A second one | **Partly** | None in the stack; the guide names replication for a server of its own (`docs/STACK.md:293`) and does not describe it | R20 |
| Single machine | A second one | **Partly** | Described and never tried (`docs/STACK.md:290-305`) | R20 |
| Single proxy | A second one | **Operator's duty** |  |  |
| Single keeper of keys | The certificate and passwords are known to more than one person | **Operator's duty** |  |  |
| Update without a stop | One process after another | **Not met** | An update stops the cabinet; maintenance mode announces it | R20 |
| Way back after an update | To the earlier version | **Partly** | Only through the copies made before it | R1 |
| Outside providers | Time-stamps, revocation, mail | **Met** | Signing waits or refuses honestly; mail is queued |  |
| One maintainer | The product outlives the person | **Not met** | One person knows and publishes it | R22 |

### 9.3 What s4 proved live and what not

Proven: hardening and limits of the containers, the separation of networks, roles of the database, secrets, refusal of root, clean
logs. **Not proven**: any backup or restore, the content of a dump, the firewall after it is applied, the loss of a disk or a
machine, several machines, an update, the switch of maintenance in the stack.

## 10. Summary

Lines are counted as they stand in the tables above; where a line joins several items of a benchmark, it says so and counts as one. The
numbers show where work is left. They are no score, and standards overlap, so one gap appears in several of them.

| Standard | Lines | Met | Partly | Not met | Operator's duty | Not applicable |
|---|---:|---:|---:|---:|---:|---:|
| SP 800-53 rev. 5, moderate | 218 | 88 | 48 | 4 | 69 | 9 |
| SP 800-53, outside the baseline | 6 | 4 | 2 | 0 | 0 | 0 |
| SP 800-190 | 24 | 5 | 7 | 0 | 9 | 3 |
| CIS Docker Benchmark | 85 | 31 | 6 | 2 | 45 | 1 |
| CIS PostgreSQL Benchmark (17) | 64 | 33 | 5 | 5 | 10 | 11 |
| SP 800-204 | 13 | 8 | 3 | 0 | 0 | 2 |
| SP 800-204A | 29 | 17 | 6 | 1 | 1 | 4 |
| SP 800-92 | 17 | 5 | 5 | 0 | 7 | 0 |
| SP 800-61 rev. 3 | 32 | 12 | 10 | 2 | 8 | 0 |
| SSDF, SP 800-218 | 42 | 28 | 10 | 0 | 3 | 1 |
| SLSA 1.2 | 8 | 3 | 3 | 2 | 0 | 0 |
| ISO/IEC 27001 Annex A | 46 | 21 | 19 | 1 | 5 | 0 |
| ETSI and RFC baselines, preservation | 38 | 27 | 8 | 2 | 0 | 1 |
| PDF and XML signature attacks | 12 | 10 | 2 | 0 | 0 | 0 |
| Ukrainian acts on signatures | 34 | 17 | 6 | 0 | 10 | 1 |
| Ukrainian acts on records and appeals | 38 | 22 | 7 | 6 | 3 | 0 |
| Ukrainian acts on personal data | 18 | 1 | 6 | 2 | 9 | 0 |
| GDPR (reference) | 17 | 6 | 6 | 1 | 4 | 0 |
| Kinds of personal data | 10 | 3 | 7 | 0 | 0 | 0 |
| State information protection (orientation) | 15 | 3 | 3 | 0 | 9 | 0 |
| Continuity | 14 | 2 | 4 | 3 | 5 | 0 |
| **All** | **780** | **346** | **173** | **31** | **197** | **33** |

## 11. Everything partly met or not met, by importance

The order weighs the harm and how likely it is for a first real installation. The last column names the lines behind each gap. Three lines
of the Docker benchmark (4.9, 5.8, 5.15) and nothing else are accepted as they are, with the reason beside them.

| No. | Gap | Remedy | Size | Verdicts it stands behind |
|---|---|---|---|---|
| R1 | Copies and recovery are unproven: scheduled copies are off by default, the health check is then silent, no restore was ever exercised, contacts and severity levels are blank | Warn at every start, and degrade the readiness outside Development, while no scheduled copy exists. Exercise a full restore on another machine, time it, and write RPO, RTO and severity levels into the guides | small (code), medium (exercise) | CP-2; CP-2(3); CP-4 (not met); CP-9; CP-9(1); CP-10; IR-3 (not met); IR-8; 800-92: 5.6; DE.AE-04; DE.AE-08; RS.MA-01; RS.MA-02; RS.MA-03 (not met); RS.MA-04; RS.MA-05; RC.RP-01 (not met); RC.RP-04; RC.RP-06; A.5.24 Incident planning; A.5.25 Assessing events; A.8.13 Backup; 5.6: 13 ч. 1–6; GDPR 32(1)(c); 9.2: Copies; 9.2: Exercise of a restore (not met); 9.2: Way back after an update |
| R2 | The outbound firewall was not in force, does not outlive a restart and covers IPv4 only | Ship a systemd unit that applies it after `docker.service`; swap the rules in one step; state or close IPv6; give a signal while it is absent; test it live after `apply` | medium | AC-4; SC-7; SC-7(5); SC-7(8); SI-4(4); 800-190: 4.4.2 Unbounded network access from containers; SM-DR8; SM-DR10; A.8.12 Leakage; A.8.20 Networks |
| R3 | `web` and `auth` can change the copies and the anchors of the audit chain, which lie beside the data | Let only `worker` and the operator's commands write there. Until then the off-machine append-only copy of the guide is the only protection | medium | AU-9; 800-190: 4.5.5 Changes to the host's files; A.5.33 Records; 8: 8, backups |
| R4 | `web`, `auth` and `worker` hold the database owner's and administration accounts and the Data Protection key | Move work that needs those accounts into one process; give the others only the application's roles. Later, a key service | large | AC-6; AU-9(4); SC-2 |
| R5 | System packages of the images are neither versioned nor watched for vulnerabilities | Scan the built images daily with a gate, make an SBOM of each image, let Dependabot watch `services/processing` for NuGet too | small | CM-8; CM-8(1); SI-2; SI-2(2); 800-190: 4.1.1 Image vulnerabilities; 800-190: 4.1.3 Embedded malware; CIS Docker 4.4 (not met); CIS Docker 5.28; PS.3.2; PW.4.4; RV.1.1; A.8.8 Technical vulnerabilities |
| R6 | The stack's images are built from a branch without provenance | Build and attest images in `release.yml`; name them in the compose file by digest; until then build from a verified release archive | medium | SI-7; SR-11; SR-4; 800-190: 4.1.5 Untrusted images; CIS Docker 4.12; PS.2.1; SLSA: Build of the stack's images (not met); A.8.19 Installing software |
| R7 | No release exists, and the repository's protections were not verified; a `v*` tag may carry its own workflow | Verify the settings listed by s11; protect tags by a rule; bind the check of an attestation to the workflow of the main branch, or build in a reusable workflow; ask for signed commits | small | PS.1.1; PS.3.1; SLSA: Build L3; SLSA: Source L2; SLSA: Source L3; A.8.4 Source code |
| R8 | Nothing asks for or checks a synchronized clock, although signatures, tokens and deadlines depend on it | Name the requirement in `docs/DEPLOYMENT.md` and `docs/STACK.md`; warn at the start when the clocks of the server and the database, or of a time-stamp, differ | small | AU-8; 800-92: 2.3.1; A.8.17 Clock synchronization (not met) |
| R9 | Protection from malware is off by default | Turn the `scan` profile on by default, or refuse to start outside Development without an explicit choice | small | SI-3; PW.9.1; A.8.7 Malware |
| R10 | No material for the duties about personal data: purposes, periods, a notice, records of processing, a copy of one person's data | A guide with a table of data, purposes and periods, and templates of a notice and a processing record; a page for the organization's own notice; an operator's command that collects one person's data; a period for the audit trail and the signed statements | medium | CM-12(1); SI-12; A.5.34 Privacy; 7.1–7.2: 6; 7.1–7.2: 8 ч. 2; 7.1–7.2: 12 ч. 2 (not met); 7.1–7.2: 2.9 (not met); 7.1–7.2: 2.10; GDPR 5(1)(e); GDPR 5(2); GDPR 30 (not met); 7.4: Signed statements about the number; 7.4: Audit trail with addresses and browsers |
| R11 | Opening a person's card, a counterparty or an appeal leaves no record | Audit such views, once an hour per person and card as with downloads | medium | 7.1–7.2: 3.11 |
| R12 | Erasure leaves contacts of counterparties, linked documents of appeals, free text and backups | Let `anonymize-account` list what it leaves; add erasure of a counterparty's contact; state the life of the copies in the guide | medium | A.5.34 Privacy; A.8.10 Deletion of information; 6: Гл. 3 п. 6, 8; 7.1–7.2: 15 ч. 2; 7.1–7.2: 2.16; GDPR 17; 7.4: Appeals; 7.4: Contacts of counterparties; 7.4: Backups |
| R13 | Destruction has no step for the expert commission of an archive and no act in the statutory form | A mark for НАФ and personnel documents that stops an act until the agreement is entered (date, number); a printed act by the annex of № 1000/5; the commission's minutes as a linked document | medium | 6: 185, 201–205; 6: Розд. V гл. 1 п. 2–6 (not met); 6: Розд. V гл. 3 п. 1; 6: Гл. 3 п. 3–4 (not met) |
| R14 | Long-term proof was never tried with a real authority or an independent verifier; copies cover PDF and CAdES only; no end dates of algorithms | Try a real time-stamp authority and an independent RFC 4998 verifier before anybody relies on it; verify the archive imprint of every form; keep a dated table of algorithms | medium | ETSI/RFC: Algorithms; ETSI/RFC: Long-term data; ETSI/RFC: Archive time-stamps; ETSI/RFC: CAdES B-LT; ETSI/RFC: CAdES B-LTA (not met); ETSI/RFC: XAdES B-LTA; ETSI/RFC: RFC 3161, asking; ETSI/RFC: RFC 4998, exchange (not met); ETSI/RFC: Extending signatures; ETSI/RFC: Watching algorithms; 5.6: Formats |
| R15 | A few texts call a signature made with a file key, or its key, "qualified" | Correct `StartAcquaintanceDialog.tsx:125`, `Identification.tsx:157`, `SignPage.tsx:132`, `documents-external.tsx:12`, `docs/SIGNING.md:3`; check what name of the tool the signature files carry | small | 5.6: 1 ч. 1 п. 27, 59; 5.6: 5 |
| R16 | Open questions of law: days off, forms, requisites, renewal of stamps, refusals, statistics | Put the 14 questions of `docs/OPEN-QUESTIONS.md` and those named here to a lawyer; then change terms and texts | small (code), a lawyer's work | 5.6: 26 ч. 4; 5.6: 5; 6: 101–128; 6: 162–173; 6: ДСТУ 4163:2020, layout of documents; 6: Statistics (not met); 6: 21–23 |
| R17 | Genuine and altered genuine signatures were tried live only through the import (s9b), never in a route (shadow updates of a genuine signed PDF among them); no genuine ECDSA or RSA sample exists to try | A person with a real key signs samples of every form; run the known attack files against them; warn when a PDF to be signed holds hidden layers | small to medium | attack: Shadow: hide |
| R18 | PostgreSQL in the stack logs neither connections nor changes of structure; checksums are not named | Set `log_connections`, `log_disconnections`, `log_statement=ddl` and a line prefix in `compose.yaml`; confirm checksums; consider pgAudit | small | AU-12; CIS PostgreSQL 1.4; CIS PostgreSQL 3.1.20 (not met); CIS PostgreSQL 3.1.21 (not met); CIS PostgreSQL 3.1.22; CIS PostgreSQL 3.1.24; CIS PostgreSQL 3.1.25 (not met); CIS PostgreSQL 3.2 (not met); CIS PostgreSQL 4.8 (not met); 800-92: 5.1.1; A.8.15 Logging |
| R19 | Signals without ready rules: alerts, boards, growth of the audit trail, telling installations of a flaw | Ship sample alert rules and one board; report the size of the trail; name a channel for security notices | medium | AU-4; AU-6(1); IR-4(1); IR-6(1); IR-6(3); SI-4(2); SI-4(5); MS-SS-5; 800-92: 4.4; 800-92: 5.3; DE.CM-03; DE.AE-06; A.8.6 Capacity; A.8.16 Monitoring |
| R20 | One machine, one database, one storage; an update stops the cabinet | Describe and try a replica of PostgreSQL and a second machine; make migrations compatible with the version before | large | SA-24; 800-190: 4.3.4 Mixing of sensitivity levels; MS-SS-9; A.8.14 Redundancy; GDPR 32(1)(b); 8: Availability; 9.2: Single database; 9.2: Single machine; 9.2: Update without a stop (not met) |
| R21 | The key of the audit chain cannot be replaced; most internal certificates end unnoticed | A command that starts a new key from a sealed checkpoint; watch every internal certificate as `web` to `auth` is watched; keep the authority's key off the machine | medium | SC-12; SC-17; SM-DR12; SM-DR13 (not met); SM-DR14; A.8.24 Cryptography |
| R22 | One maintainer: nobody else reviews or can take over; `CODEOWNERS` misses package and hosting files | A second reviewer for sensitive paths; complete `CODEOWNERS`; a short supply plan with a deputy | small (files), organizational | CM-3(4); SR-2; SR-6; PO.2.1; PW.2.1; PW.7.2; SLSA: Source L4 (not met); 9.2: One maintainer (not met) |
| R23 | Accounts have no end date, unused ones stay, rights are not reviewed | A report of rights and last sign-ins; an optional block after N days; an optional end date of an account | medium | AC-2(2); AC-2(3) (not met); AC-6(7); A.5.16 Identity management; A.5.18 Access rights |
| R24 | Databases, with texts read from files, are encrypted only by the disk | Make the encrypted disk a named condition of the checklist; consider encrypting the texts | small (guide), large (code) | SC-28; SC-28(1); GDPR 32(1)(a); 7.4: Texts read from files; 8: Confidentiality |
| R25 | Images carry shells, package managers and setuid programs | Use a slim base without a shell for the cabinet; remove setuid bits in the others | medium | CM-7; CM-7(2); CM-7(5); 800-190: 4.1.2 Image configuration; CIS Docker 4.3; CIS Docker 4.8 (not met) |
| R26 | The broker and the cache know their clients by password; the cache's accounts share one channel | Client certificates for both; rights to publish by role | medium | IA-3; MS-SS-4; SM-DR6; SM-DR18 |
| R27 | Small files can cost much work: 18 seconds for a 300 KB archive | Stop unpacking at the limit, before the time is spent; retest | small | SC-5; attack: ZIP oddities |
| R28 | No absolute ceiling of failed passwords | Keep as accepted while the second factor is mandatory, or lock for the owner's confirmation after a large total | small | AC-7 |
| R29 | No notice of the terms of use before the sign-in | An optional text of the organization on the sign-in page | small | AC-8 (not met) |
| R30 | No exchange through СЕВ ОВВ and no transfer to an archive | Deliberately postponed: keep the texts honest; plan it only for public bodies | large | 6: 7, 10–16, 22–28 (not met); 6: 207–217 (not met); 6: Наказ № 1886/5, electronic archive (not met) |
| R31 | The database socket is open to every local user, and `pg_hba` admits every address (without effect now) | Socket rights for one group; remove the last line | small | CIS PostgreSQL 5.3; CIS PostgreSQL 5.4 |
| R32 | HEIC photos keep their hidden data, the place included | Re-encode or strip them, or say so at the upload | small | 7.4: Photos with hidden data |

## 12. What an organization must do itself before using the cabinet for real documents

**Decide and write down**

1. Ask a lawyer: which acts bind the organization; whether the exception of art. 2 of the Law 2155-VIII covers its use; which documents may be
   signed with a file key and which need a qualified signature or a notary; the open questions on appeals (R16).
2. If it is a public body or holds information protected by law: choose the way of protection (an authorized system by a profile, or a
   certificate) **before** real data enter (section 8).
3. Name the people: administrator, a deputy, who is responsible for personal data, who answers incidents. Fill in the contacts of
   `docs/INCIDENT-RESPONSE.md`.
4. Approve the nomenclature of cases with periods, an expert commission, and who may destroy documents.
5. Write the purposes, grounds and periods of personal data, a notice for people, a record of processing, undertakings of employees; decide
   whether the Ombudsman must be told.
6. Choose how much data and time may be lost (RPO, RTO), and set copies by it.

**Prepare the machine**

7. A dedicated, updated Linux server with AppArmor or SELinux, few people with access to it and to Docker, an encrypted disk, a synchronized
   clock.
8. Apply the outbound firewall, make it survive a restart, and check it.
9. Turn on scheduled copies. Take them off the machine to storage that cannot be rewritten. Keep the Data Protection certificate and the
   passwords apart from them, with two people.
10. **Restore everything once on another machine, and note the time.**
11. Turn on the scan for malware.
12. A real TLS certificate, mail with SPF, DKIM and DMARC, passwords of its own; no demo accounts and no mail folder.
13. Take a released, verified version once releases exist, and note the version in use.

**Keep it working**

14. Watch `/health/ready` of every process from outside, the age of copies, free space, the end of certificates; read the audit trail by a plan.
15. Install updates within the terms of `SECURITY.md`; rebuild images with `--pull --no-cache`.
16. Review people's rights every quarter; block those who left at once.
17. Exercise an incident and a restore twice a year.
18. Teach signers: the key file and its password are theirs alone, never on a shared drive; the certificate is revoked when lost.

## 13. Not assessed, and why

- **Texts I could not read.** The CIS Docker Benchmark 1.8.0 (registration; Docker's open list of an earlier version was used); a CIS benchmark for
  PostgreSQL 19 (none found), and item 1.5 of the one for 17; ISO/IEC 27001, ISO 22301 and ДСТУ 4163:2020 (sold); НД ТЗІ 2.5-004-99 (the site
  refuses automated reading); the list of periods of № 578/5; № 1886/5 (known from the repository's own research only).
- **Laws from copies.** The Parliament's site returned an empty page and its open data refused, so articles come from iplex.com.ua. The ends of № 55
  and № 1000/5 were not read. Changes after the editions named are not covered.
- **ETSI documents**: judged by the known structure of validation and the profiles, not clause by clause.
- **Never proven live by any stream**: a backup or a restore; the firewall after it is applied; genuine and altered genuine signatures, ДСТУ,
  time-stamps, signed PDFs; destruction, annulment and resolutions; abuse of the broker by a taken container; several machines; an update; runs of
  CI and of a release; sign-in through an outside provider or a directory.
- **The settings of the repository on GitHub, of Docker's daemon and of the host**: not inspected.
- **Vulnerabilities of the images' system packages**: not matched against advisories, for want of a scan.
- **NIST families AT, CA, MA, PE, PL, PM, PS, PT, RA**, and Annex A outside the controls asked for: outside the task.

## 14. Sources

Read on 27 and 28 December 2026.

- NIST: [SP 800-53 and 800-53B in OSCAL](https://github.com/usnistgov/oscal-content), [800-190](https://csrc.nist.gov/pubs/sp/800/190/final),
  [800-204](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-204.pdf),
  [800-204A](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-204A.pdf),
  [800-92](https://nvlpubs.nist.gov/nistpubs/Legacy/SP/nistspecialpublication800-92.pdf), [800-61 rev. 3](https://csrc.nist.gov/pubs/sp/800/61/r3/final),
  [800-218](https://nvlpubs.nist.gov/nistpubs/SpecialPublications/NIST.SP.800-218.pdf).
- [SLSA 1.2](https://slsa.dev/spec/v1.2/), [docker-bench-security](https://github.com/docker/docker-bench-security),
  [CIS Docker](https://www.cisecurity.org/benchmark/docker), [pdf-insecurity.org](https://pdf-insecurity.org/), [GDPR](https://gdpr-info.eu/).
- Ukrainian acts, named with their editions in sections 5 to 8: № 2155-VIII, 2801-IX, 851-IV, 80/94-ВР, 393/96-ВР, 2939-VI, 2297-VI; постанови КМУ № 1298 (2023),
  764 (2024), 798 (2023), 55 (2018), 712 (2025); накази № 1000/5 (2015), 578/5 (2012), 1/02-14 (2014). Official texts: [zakon.rada.gov.ua](https://zakon.rada.gov.ua/).
