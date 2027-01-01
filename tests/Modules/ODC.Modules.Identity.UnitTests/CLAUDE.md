# CLAUDE.md — ODC.Modules.Identity.UnitTests

The tests of the module Identity: `Auth/` and `Profile/`. The commands, the PostgreSQL databases, the helpers and the
rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Identity.UnitTests/ODC.Modules.Identity.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Identity.UnitTests -c Lead --no-build
```

## What is tested

- account activation on **PostgreSQL** (`AccountActivationTests`: two requests at the same moment send one code, old
  requests swept at the start and every hour, another browser getting a request of its own that cannot use up the
  owner's attempts — at most a few an hour — and follows the newest code, so the owner whose browser asked second enters
  the e-mailed code there, a silent pause that begins with the answer of any wrong code, long codes after the ceiling
  (no more pauses, a six-digit code sent before opens nothing, typed in any case and spacing), wrong codes of several
  browsers at once all counted, every spelling Identity finds the account by sharing its limits, parallel wrong codes
  all counted, guesses of many browsers at once comparing no more codes than the limits allow — the decryptions counted
  — and a right code taking its reservation back, a stranger learning nothing of the account behind an address —
  unknown, with a password, blocked, paused, long codes, activated meanwhile — and the activation leaving the address's
  limits as they were, codes budgeted per network under a ceiling of the address; the right code entered twice by one
  browser at once opening the password step for both and counting nothing — `CountingProtection.RunDuringNextCompare`
  runs the other request between a reservation and its comparison —, a check that compares nothing audited with its
  reason, the password step leaving nothing half done when cut off after the validators and setting nothing on an
  address changed meanwhile — `HookedPasswordValidator` —: reviews R1-W04-1 to 3);
- the tokens of an organization's identity provider (`SsoTokenTests` on `FakeIdentityProvider`: each check of
  `docs/JWT-CONFORMANCE.md`; the whole sign-in is `SsoTests` of the integration tests);
- the answers of a SAML 2.0 provider (`SamlAssertionTests` on `FakeSamlProvider`: every check, the wrapped signatures and the
  other known forgeries; the whole sign-in is `SamlTests` of the integration tests);
- the sign-in with an organization's directory: `DirectorySignInTests` (on `FakeDirectory`: every refusal is one answer after
  one search and one password sent, which passwords never leave the cabinet, parallel guesses within the limit),
  `LdapClientTests` (the real client against `LdapTestServer`, a directory over TLS on the loopback), `LdapWireTests` (what a
  hostile address looks like on the wire) and `LdapSettingsTests`;
- a profile photo refused for malware (`Profile/PhotoMalwareTests`);
- the replacement of one's own authenticator, the e-mailed code an enrolment needs after an administrator's reset and the
  notices of security changes (`AccountSettingsTests`, `ProfileTests`, `SignInSessionTests`: audit AUTH-01 to 03);
- the colours of the interface (`InterfaceColorsTests`: per person and theme, replaced, reset, refused whole, gone with the
  account);
- account settings, the profile (a platform administrator's own taxpayer number: entered, refused, reset to unconfirmed;
  one's own new address closing the activation requests of the former one, unproven until the code e-mailed to it
  confirms it — review R1-X01: only its account, the address it went to and ten minutes, every code counted by a guard
  of its own first, never the sign-in's lockout, the previous e-mail's code still in force, a pasted code with Unicode
  spaces or dashes read: reviews R1-Y03, R6-Y05 —, and an unproven former address told anonymously, review R1-Y02; a
  profile change decided on the account as the step-up left it and made again after a lost race, an address changed
  elsewhere meanwhile not moved back without the code: review R1-Y04);
- a code e-mailed to a former address opening nothing after the change, even one racing it, the sign-in throttle
  (`SignInThrottleTests`: parallel attempts of one source never pass the free failures, spellings counted together,
  saturating waits, the bound on sources and a clean-up that leaves a tenth of it free) and how many passwords are hashed
  at once (`PasswordLaneTests`: RATE-09; turns kept for known devices, R1-C06; a known device that
  waits taking the first turn of either kind that comes free, losing none and holding none twice, R4-D02);
- the sessions of a sign-in and of a request that re-issues its tokens (`SignInSessionTests`: a sign-in bound to its device is prolonged by no change of its own; the real sign-in manager,
  both token handlers and the second step's use cases on a browser of cookies; `AccountSaveHook` runs an administrator's
  reset, block or end of the sessions around the n-th save of the account — nothing is issued, no recovery code used, no
  authenticator enabled or replaced — reviews R1-Z01, R1-Z03 —, the request's own changes go on, two changes of the
  stamp at once from one browser keep it signed in and a renewal under way too, while an administrator's ends them —
  R1-A03 —; a change of one's own e-mail, number, password, recovery codes, authenticator or other sign-ins by a request
  whose sign-in was ended, before its save or during it, saves nothing, and one that met a harmless parallel change is
  made again — R1-A02 —; the cookies written as the response starts, by an exception's answer too and never for a
  sign-in that ended meanwhile — JWT-05 —, a read refused once its sign-in ended, a copied refresh token told to the
  owner, a tampered cookie counting as none, an address without an endpoint renewing nothing — PIPE-03; attempts whose
  client hung up are audited — R1-C01 —, the last second of a sign-in — R1-C03 —; a signing key in hardware that is silent
  ends no sign-in, counts no right password and hides no saved change or recovery codes — R1-D01, R1-D02; these wait the ten
  seconds of the lane in real time —, a stolen cookie of a bound sign-in told to the owner once — R1-D06);
- `IdentityServiceTests` (an account found by every spelling of its domain, a real `UserManager` configured like the
  cabinet: password rules, lockout — parallel wrong codes all counted and no more than five checked, one try per
  lockout, every further lock twice as long up to a day, a password reset lifting the lock like an unlock, the owner's
  e-mail written with the lock at most once an hour —, replay-protected TOTP (a right code that met a parallel attempt
  accepted, a code another request used meanwhile still refused), the saves of an account made again after a parallel
  attempt changed it (`AccountSaves`, review R1-V04: ending the sessions, unlocking, a recorded sign-in — through
  `SignInFlow.RecordSignInAsync` itself —, a change that keeps losing given up with a clean change tracker), an account
  blocked elsewhere while a code was checked staying blocked with its new stamp, no session issued for it and a lock
  notice claimed meanwhile not written back by the stale account (review R1-Y01, R1-W04-4), locks by wrong current
  passwords and step-up codes audited (R1-W04-5), encrypted recovery codes, the breached password check over a fake HTTP
  handler, the claims factory).

Sign-in, 2FA, sign-out and the activation endpoints (cookies, the sign-in manager) are covered by
`tests/ODC.IntegrationTests` (the real host over HTTP).
