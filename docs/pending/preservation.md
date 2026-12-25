# Evidence records of closed cases (RFC 4998)

For `CLAUDE.md` (the server's guide), `docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`, `docs/INCIDENT-RESPONSE.md` and
`docs/threat-model.md`. Code: `src/Modules/ODC.Modules.Documents/CaseFiles/Preservation`.

## What it is, and what it is not

Every closed case with documents gets one evidence record (ERS, RFC 4998): a hash tree over the files the case keeps and
an RFC 3161 time-stamp of a qualified provider over its root, renewed for as long as the case is kept. It proves that those
files **existed and have not changed since the times of the stamps**. It does not extend the signatures (it is no ETSI LTA
level), does not make an invalid signature valid and does not change a signed file or a signature. No text may say more.

**The records have not been cross-checked with an independent ERS verifier, nor has a stamp been taken from a real
provider.** The tests compute hash trees by hand and use an authority of their own. Do both before relying on the feature.

## Rules

- Off by default. `state` is `Closed` or `Transferred`; a case being destroyed, or destroyed, is neither stamped nor renewed.
- Covered: the files of the documents, their valid signatures, the received containers of imported documents, and the list
  of all of them (`evidence/objects.json` of the archive package). Annulled signatures are not.
- The tree is deterministic: one flat list of digests in binary order. The root is the token's imprint.
- **Time-stamp renewal**: a new stamp over the digest of the newest token, in the same chain. No file is read.
- **Hash-tree renewal**: only when `DigestAlgorithm` is stronger than the record's. Every file is read and checked, and a new
  chain covers each file's digest together with the digest of every chain before. A weaker setting changes no record.
- A renewal is due `RenewAfterDays` after the stamp or `RenewBeforeDays` before the end of the authority's certificate,
  whichever is first (of a certificate shorter than that, half of its remaining time). The moment is kept with the record, so
  a changed setting applies from the next stamp.
- A damaged file is never stamped anew. It puts off the stronger tree, never a renewal that is due: the record would
  otherwise lose what it proves of the other files.
- A late renewal is still made, but a verification then answers `RenewedTooLate`.
- Only a token the cabinet verified is kept: its signature, imprint, nonce, the authority's usage, its chain to the trust
  list and its revocation. Anything else is a failure, never a stored token.
- National algorithms are left out: the IIT library names neither the authority's certificate nor its end for such a token,
  so no renewal could be planned. The authority must sign with ECDSA or RSA and SHA-2.
- After a failure the case waits 15 minutes, twice as long each time, a day at most. A failure on the authority's side ends
  the round for the organization, so a provider that is down is asked once, not once per case.
- One failure, one alert: a damaged document or signature is recorded by `DocumentIntegrity` as in the regular check
  (`CaseFileIntegrityService`), without a second audit entry. An authority that does not answer is logged and shown only.

## Settings (`Documents:LongTerm:TimeStamps`)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `false` | Stamps closed cases and renews their records |
| `AuthorityUrl` | none | The RFC 3161 service, by its DNS name; required when enabled (the start exits otherwise) |
| `DigestAlgorithm` | `SHA-256` | `SHA-256`, `SHA-384` or `SHA-512` |
| `RenewBeforeDays` | `90` | Before the end of the authority's certificate |
| `RenewAfterDays` | `730` | The longest age of a stamp |
| `OverdueAfterDays` | `7` | How late a renewal may be before the readiness is degraded |
| `Period` | `00:10:00` | How often the server looks for work |
| `BatchSize` | `20` | Cases per organization and round, one request each |
| `TimeoutSeconds` | `30` | One exchange with the authority |

The host must be one the signing may contact (the trust list, the known servers, `Signing:AllowedHosts`) on an allowed port.
The connection goes through `PublicAddresses`, without a proxy or redirects; an answer is at most 64 KB. `http` is accepted
in production because most providers offer nothing else: the request holds a digest alone, and the answer is signed and
verified. Turning the feature off keeps the records and stops their renewal; the page says so.

## API, audit, readiness

- `GET /api/v1/case-files/{id}/evidence` and `POST /api/v1/case-files/{id}/evidence/verification`, both for whoever keeps the
  case (`documents.casefiles`; 404 otherwise). 409 `evidence_missing` before the first stamp. The verification reads every file.
- Audit: `casefiles.evidence-stamped`, `casefiles.evidence-renewed`, `casefiles.evidence-failed` (once per new reason),
  `casefiles.evidence-verified`.
- Health check `documents-evidence`: degraded only while the feature is on and a renewal is later than `OverdueAfterDays`.
- The background service works in every ready organization, one server at a time (an advisory lock of the organization's
  database), and never waits for the authority inside a transaction.

## Tables (organization's database)

- `case_evidence`: a row per case (`case_file_id`, foreign key `RESTRICT`), the record and the list it covers, the times, the
  authority, the failure and the next attempt, `xmin`; index on `renew_at`; checks `ck_case_evidence_record`,
  `ck_case_evidence_failure`, `ck_case_evidence_counts` and those of the enums.
- `case_evidence_files`: the covered files (`case_file_id`, `storage_key`; `CASCADE`). `document_id` has no foreign key.

Both need a migration, with the checks.

## Archive package and destruction

- The package of a case holds `evidence/record.ers` (DER), `evidence/objects.json` and `evidence/README.txt` (in both
  languages): everything an independent verifier needs. The received container of an imported document is in `received/`.
- A destruction deletes both rows with the case's last documents: a record of files that are gone proves nothing, and the act
  and the record of every document stay. Until then the record is kept as it is.

## Pitfalls

- Never write `case_evidence.record` or `inventory` again by other code: every later stamp covers their very bytes.
- A new kind of file kept for a document goes into `EvidenceFiles` as well as into `DestroyedFiles.KeysOf`; it is covered only in
  cases stamped afterwards.
- A restore of an organization brings back the records of its backup. Renewals missed since are made at the next round.
