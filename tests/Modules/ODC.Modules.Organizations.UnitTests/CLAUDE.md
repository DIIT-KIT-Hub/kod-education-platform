# CLAUDE.md — ODC.Modules.Organizations.UnitTests

The tests of the module Organizations. The commands, the PostgreSQL databases, the helpers and the rules every test
project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Organizations.UnitTests/ODC.Modules.Organizations.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Organizations.UnitTests -c Lead --no-build
```

## What is tested

- the states of an organization through its slices and the real `OrganizationProvisioning` where no organization's
  database is opened (`OrganizationStateTests`: unknown, the last active one, a resume of an active one, rotations
  without own roles or under way, the registry following a renamed root unit, a failed creation's cleanup that removes
  only what the database still calls being created, a failing deletion tried again after growing pauses, its reason and
  moment kept for the card, one whose trail is being archived put off without a failure, an empty trail recorded once
  however often it is tried (reviews R4-W05, R5-V05); the lifecycle lock — while another operation holds it, a
  suspension, resumption, rotation and deletion answer `organization_busy` and change nothing, another organization goes
  on, suspensions take turns under the lock of the platform's administrators so the last active organization stays, and so
  does one without which nobody administers the platform (audit finding TEN-04), the operator's backup and
  restore wait for it and decide on the state read under it, review R5-08; the creation's root choice and steps and the
  queue that wakes the background work are in `OrganizationDomainTests` of `ODC.Platform.UnitTests`);
- the page of the backups and the request for one (`Backups/BackupSliceTests`);
- the maintenance of the cabinet (`Maintenance/MaintenanceSliceTests`: only a platform administrator plans, changes and ends a
  window, with the step-up; the public status tells nothing before the announcement; the limits, the list of windows, a stale
  revision, the bypass turned on only during a maintenance and audited);
- the rest is in the integration tests.
