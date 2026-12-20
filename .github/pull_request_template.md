## What and why

<!-- One change per pull request (CONTRIBUTING.md, "Workflow"). Name the review IDs it closes, if any. -->

## Checks

- [ ] Built and tested as `CONTRIBUTING.md` ("Before you open a pull request") says; the docs this change makes wrong are updated.
- [ ] A model change comes with its migration appended to `tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt`; no merged migration is changed.
- [ ] A new endpoint names its permission, keeps the antiforgery token, is in `IsolationMatrixTests` if it takes an identifier, and `docs/API.md` is regenerated.
- [ ] **IIT library files changed** (`src/ODC.Web/Native/iit/**`, `src/ODC.Web/wwwroot/lib/eusign/**`): paste the result of `node tools/IitProvenance/verify.mjs --data` (the browser files and the native modules) below (the workflow "IIT provenance" runs it too) — or write "not touched".

```text
verify.mjs:
```
