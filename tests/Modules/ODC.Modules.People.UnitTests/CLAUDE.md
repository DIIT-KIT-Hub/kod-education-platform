# CLAUDE.md — ODC.Modules.People.UnitTests

The tests of the module People: `Users/`, `Roles/` (with the audit log), `Structure/`. The commands, the PostgreSQL
databases, the helpers and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.People.UnitTests/ODC.Modules.People.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.People.UnitTests -c Lead --no-build
```

## What is tested

- the list of accounts (`ListUsersQueryTests`: the SQL on a `SqlRecorder` — the shown position is one lateral read for
  the page's rows only, none in the count —, the primary position shown);
- scoped administration (PostgreSQL; the user card offers only what the commands allow and shows the tax number only to
  who may change the account, its absence to every administrator of the person, one number per account, refused only for
  the accounts the administrator may see and only when it changes — no oracle over other organizations, trial imports
  included, which are rate limited; the answers to a right and a wrong guess compared whole —, the import counts what an
  account holds everywhere; an account compared with the administrator where its positions are, review R2-C01);
- the last administrator of the platform kept by every path — the card, an import, blocking, a password reset, a role —,
  with a silent organization and a change under way (`LastAdministratorTests`, audit finding TEN-03; an import taking
  the lock only for an administrator and only for its save, review R2-C03, and one without it rolled back whole when an
  account it blocks was made an administrator meanwhile, R2-D05);
- an address an account of another organization has (`ForeignAddressTests`, audit finding TEN-05): the neutral answer, the
  entry in the platform's trail without the address, the day's limit after which a free and a taken one answer alike, an
  import and its trial counted the same way;
- user security (a blocked account told of a new address and of a password reset, the notice of a password reset to a
  blocked account calling to no activation, the owner told of an authenticator reset, resets and an end of the sessions
  audited by the save that makes them, an administrator's change of the address closing its activation requests, a card
  saved over a parallel attempt but not over another profile — reviews R1-X02, R4-W05 —, an unblocked account that
  awaits activation called to it once by the save that unblocks it, nobody by blocking, for an account with a password
  or after a refusal — R1-A01);
- invitations and export (by a taxpayer number only for a platform administrator), the import (`UserImportTests`: the
  file checks, every refused row with its reason, one account per address, the taxpayer number once per person in the
  file and the database and an empty cell keeping the stored one, a blocked account losing its sessions, live
  connections closed only after the commit (review R1-C05), one it unblocks
  while it awaits activation called to it (review R1-A01) and counted apart from the invitations, without configured
  e-mail too (R1-B03), the accounts it created taken back when their positions
  cannot be written; `SheetError` makes the fake spreadsheet fail like a damaged file);
- a platform-wide permission lost by a position, an individual permission, the import or a departure ending the person's
  sign-ins, one's own current one kept (`LostPowersTests`, JWT-01);
- roles (taking a platform-wide permission away ends the holders' sessions) and the audit log (a page merged from the
  platform's and an organization's trails read whole from the trail of each entry — the SQL on a `SqlRecorder`: the
  candidates only identifiers and moments, the whole rows only by the page's identifiers —, a trail counted only when it
  goes on past the page and the client holds no total of the filters, a total never below the entries read and exact on
  a last page: review R5-12; a read of the log audited in the platform's trail and a read of one organization's trail in
  that trail too, never naming the searched text, and only in the platform's while the organization is suspended; one entry of it,
  `AuditEntryTests`: who opens it in which trail, one 404 for everything else, the read audited by the entry's identifier);
- organization boundaries of shared accounts, the unit tree, the unit list and moves (`UnitAdministrationTests`) and
  unit types, spreadsheets (`UserSpreadsheetTests`: the РНОКПП column under its usual names too);
- what an identity system may do with accounts (`AccountProvisioningTests`): the marks, one answer to every taken address and
  its daily limit, nobody else's people seen, an account that holds more or works elsewhere out of reach, a removal and a return;
- an import file refused for malware (`ImportMalwareTests`);
- workbooks checked before they are opened (`UserSpreadsheetTests`: an archive that unpacks to far more than it weighs,
  a sheet with a cell far away) and read without evaluating anything (`WorkbookReaderTests`, audit WEB-01: a formula
  refused by its cell within seconds, ranges over the whole sheet not walked, numbers and dates shown as ClosedXML shows
  them, one long shared text not multiplied, the lane of the imports); a CSV export in which no field begins a formula
  whatever the separator (audit WEB-05).
