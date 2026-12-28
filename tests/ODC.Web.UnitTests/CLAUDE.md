# CLAUDE.md — ODC.Web.UnitTests

The tests of the host, `ODC.Web` (`Hosting/`, `Limits/`, `Logging/`, `Realtime/`, `Reports/`, `Migrations/`), and of what only the assembled cabinet shows,
with every module in it (`Endpoints/`, `Auditing/`). The commands, the PostgreSQL databases, the helpers and the rules
every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/ODC.Web.UnitTests/ODC.Web.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.Web.UnitTests -c Lead --no-build
```

## What is tested

- the SignalR hub and live senders (`RealtimeTests`: fake hub context and clients), the runtime check
  (`RuntimeVersionTests`: outside Development a runtime or ASP.NET Core older than 11.0.1 stops the start and is named,
  a revision changes nothing, Development only warns, `Runtime:MinimumVersion` only raises the minimum and a value that
  is no version stops the start; CI's `runtime-gate.mjs` steps name `RuntimeVersion.Minimum` and `global.json` pins an
  SDK of its band — review R7-W08);
- the readiness check (`DatabaseHealthCheckTests` on **PostgreSQL**: degraded while the outbox holds dead messages or an
  e-mail died within the last day — review R4-Y05; `StorageHealthCheckTests`: degraded while the disk is almost full;
  `JwtKeyHealthCheckTests`: degraded while a signing key in hardware makes no signature; `BackupHealthCheckTests`: a failed or old
  scheduled backup);
- the messages between servers (`BackplaneTests`: the settings, the readiness);
- a start that cannot go on, as a process of its own (`StartRefusalTests`: wrong settings are named and exit 2; a database
  that does not answer is a fatal line and exit 1, never an exception nobody handles — security test W4A-02);
- settings validation (`SettingsValidationTests`: what outside Development stops the start, the first administrator's
  address by the rule of every account — R4-Z03 —, a sender address with a name refused naming `Email:FromName` — R4-X06
  —, `Organizations:SeparateRoles=false` with the master's application role or an administration account refused in
  every environment, the connection budget term by term, rate limit ranges — the platform's and every module's options share the section `RateLimits` — and the limits `e2e-server.mjs` sets — R7-A02
  —, SCRAM verifiers of role passwords);
- the rate limits (`GeneralRateLimitsTests`: who a request is counted for, a renewal for its cookie and address — R1-D04 —, the line of the requests under way, signing out,
  the wider IPv6 networks; `AddressRateLimitTests`: every path, before the sign-in), whose `X-Forwarded-For` is believed
  (`TrustedProxyTests`: the proxies of the settings and the loopback, a stranger's ignored with a warning, R4-C06), the kept readiness
  (`ReadinessReportTests`), the sizes of requests (`RequestSizeTests`: 1 MB, and every endpoint that takes a file or a signature names its own),
  a person's live connections and typing (`LiveLimitsTests`), the connections closed with their sign-in
  (`LiveSignInsTests`: PIPE-04), the CSP reports (`CspReportsTests`), the text log
  (`TextLogTests`: an event stays on its line, a full file is followed by another one), the level of a request's line
  (`RequestLineLevelTests`: a deliberate 503 is one warning a minute for each code, never an error, R4-C06) and the log table's step of the start
  (`LogTableTests` on **PostgreSQL**: it touches the table only while the application role holds something of it, R4-X03);
- the gate of the maintenance in the real pipeline (`MaintenanceHostTests`: the marks of what the host maps itself — the health, the
  client's page, the reports of the policy, the live connection —, and the health of every role answering during one); the
  rule itself is `MaintenanceGateTests` of `ODC.Platform.UnitTests`, the operator's `maintenance` command `OperatorCommandTests`;
- the secrets systemd hands over and the data folders open to every account (`ServiceCredentialsTests`, audit OPS-04);
- the operator commands (`OperatorCommandTests`: the command and the host's settings apart, wrong arguments exit 2 with
  the usage — `audit-archive` too —, `trust-list` shows the held list and approves only by its tag, `outbox`, `email`
  and `platform-key` refuse wrong arguments and keep `--yes`, a cancelled command says that what was finished stays —
  R5-W03 —, SIGTERM, SIGHUP and SIGQUIT cancel like Ctrl+C and a second one ends the process — R5-N08 —, also when the
  terminal they are told to is gone — R5-Z04 —, settings the start would refuse named without a stack trace — R4-W05);
- the conventions of the endpoints (`EndpointConventionsTests`: every class mapped once and without state, a tag for each, a
  body of another media type and a 413 that keep their codes);
- request contracts (`RequestContractsTests`: every annotation with its message in both languages, nested contracts and
  lists, a number that names no value of an enum, the handler never called);
- the audit writer and its record of changes (`AuditChangesTests`: a save that lost a race, was cancelled or refused and
  is made again writing its entry once, an attempt the command threw away or took back (`IAuditLogger.Discard`) leaving
  none — reviews R1-Y04, R1-Z02, R2-Z02 —, added, changed and removed entities before and after, masked secrets and
  content, complex properties under their path, brief records, the shape of a type read once, a later save naming its
  own entity, the saves of both databases on one entry);
- how exceptions of the API become problem details (`ApiExceptionHandlerTests`); what anybody can send to make the server
  fail, on a real Kestrel (`AnonymousFailureTests`: PIPE-02, no error in the log; every security header on a 500 and a 404:
  PIPE-07); `odc-command` as isolated as `odc.service`, and the worker's unit (`DeploymentSamplesTests`: OPS-N1); where the telemetry may
  go (`TelemetrySettingsTests`);
- the health of the log's sinks (`LogSinkHealthTests`: the PostgreSQL sink's account of its retention, in any culture,
  keeps the readiness healthy and counts nothing; a failure degrades it for 15 minutes, counts in `odc.log.failures` and
  goes to the error stream; anything but that very account — another sentence, several lines — is a failure);
- the spans of the telemetry (`SpanRedactionTests`: no password hash, address, secret statement or code of a printed copy in
  a span, R4-C05; `TelemetryRegistrationTests`: a host with the real registration, so a redactor, the sampler or the closed
  propagation that is no longer registered fails, R4-D04) and the logged addresses (`SecretPathsTests`: that code hidden, behind an organization's prefix too).
