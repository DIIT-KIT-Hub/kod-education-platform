# S9 — Readers of signed files and the honesty of their verdicts

Status: FINAL (2026-12-28). **Coverage is partial**: only trials ran, no import was ever committed, and a large part of
the requested attacks was not run ("Not tested" below). No forged file earned a better verdict than it deserved among
the few forgeries tried; that is not evidence about the ones not tried.

## Scope

`POST /api/v1/document-imports`, the path that runs the cabinet's signature readers on strangers' files.
**A. Robustness**: can a crafted file crash, hang or exhaust the process, or reach an internal resource?
**B. Honesty**: can a forged or altered file earn a better verdict than it deserves?

## Method

- Material: OpenSSL 3 throwaway RSA keys and self-signed certificates (`scripts/s9/gen.sh`), malformed inputs
  (`genrob.mjs`, `genzip.py`).
- Live: 23 trial requests (`commit=false`) as `b.vasylenko@odc.local` in the organization `ORG`: 20 were processed
  (7 at 01:07–01:08 UTC, 13 at 01:13), 3 answered 429. The limit is 20 imports an hour per person, trials included.
- Code reading of the import, the verifier, `SafeZip`, `XadesDocument`, the chain building and the client's display.

In the table: **live** = observed on the stack; **code** = read only, never exercised; **not tested** = neither.

## Coverage

| Area | Basis | Result |
|------|-------|--------|
| Self-signed certificate, enveloped CAdES | live | accepted, `Indeterminate/UnknownIssuer`, level BES, time from the signature's own attribute |
| Same, detached with its original | live | the same verdict |
| Invented name and well-formed taxpayer number in the subject | live | reported as the certificate says, under `Indeterminate/UnknownIssuer` |
| Two signers, both self-signed | live | both listed, each `Indeterminate/UnknownIssuer` |
| Detached without its original | live | refused, `import_original_missing` |
| Detached over other bytes | live | refused, `signature_invalid` |
| CMS without `signing-certificate-v2` | live | refused, `signature_invalid` |
| CMS with 17 bytes after it | live (trial) | **accepted** — S9-01 |
| ASN.1: depth 200 000, oversized length, 2 million elements | live | refused, `signature_unreadable`, 45–360 ms |
| XML: external entity (alone and paired), entity bomb, depth 100 000 | live | refused, `signature_unreadable`, 52–86 ms |
| ZIP: one entry of 300 MB | live | refused, `signature_container`, after **18.2 s** — S9-02 |
| ZIP: total size over the limit; 101 entries | live | refused, `signature_container`, 565 ms and 73 ms |
| ZIP: duplicate names, traversal, broken signature entry | code | 429, never ran; `SafeZip` refuses duplicate names and keeps entries in memory only |
| CMS named `.pdf`; unsigned PDF named `.p7s` | live | refused, `file_content_mismatch`; `signature_unreadable` |
| Requests to addresses named in a certificate (AIA, CRL, OCSP) | code | `DisableCertificateDownloads=true`, `RevocationMode=NoCheck`; revocation is asked only after a trusted offline chain. No certificate with such addresses was sent, and outgoing connections were not watched |
| Display on the card and the public page | code | `importVerdicts.ts`: «Підтверджено не все» or «Недійсний» with the reason, never «Перевірено». Not looked at with a real imported document |
| Lifecycle of a committed import: send, edit, delete, annul | code | `Document.CanBeDeleted` excludes imported documents, `IsEditable` admits only drafts and refused ones, `AnnulmentRules` refuses imported ones. **Not tested**: nothing was committed |
| Limit of 20 imports an hour per person | live | enforced, 429 with `Retry-After` |

After the batteries the `web` container had restarts=0 and OOMKilled=false, running since 2026-12-27 22:46 UTC (checked
again at 01:37 UTC). A search of the last 400 lines of its log after the batteries showed no unhandled exception; the
whole log was not read.

## Findings

### S9-01 (Low) — Bytes after a CMS signature are accepted and make the file "another" one

**Fixed after the test** (in the working tree, not deployed to the stack, not re-tested by this stream).

- Where: `Decode` in `Signing/Services/DocumentSignatureVerifier.cs`; the comparison by `ContainerSha256` in
  `Documents/Import/Services/SignedDocumentImporter.cs`.
- Proven: a trial import of `env_trailer.p7s` (`env_cades.p7s` and 17 bytes) was accepted with the verdict of the file
  without them. `SignedCms.Decode` ignores what follows the first object.
- Not proven: that committing both makes two documents. It follows from the code (a duplicate is found by the SHA-256 of
  the whole container, which differs), but the commit was never executed: every attempt met the hourly limit.
- Impact: one signed file could be registered several times, and a stored signature file could carry bytes nobody
  signed. The signed content, signer and verdict do not change, so it is no forgery.
- Repro: `gen.sh`, `genrob.mjs`, then `imp.mjs <account> trial out/env_trailer.p7s`.
- Fix made by the parent: `Decode` refuses a CMS file with any byte after its first object (`signature_unreadable`), with
  unit tests.
- Left to consider (reasoning, not tested): the unsigned parts of a CMS file (unsigned attributes, extra certificates) can
  be changed without breaking the signature, which also gives another SHA-256. A duplicate check that must resist this
  has to compare the signature values, not the container.

### S9-02 (Low / informational) — A ZIP of about 300 KB occupies an import for 18 s

- Where: `SignedDocumentImporter.cs:87-93` (the malware scan) and `:150` (the lane).
- Proven: one trial of `zipbomb_big.asice` took 18 172 ms (the server's log: the command 18 151 ms); the other refusals of
  that battery took at most 565 ms. Measured once.
- Cause: **inferred, not measured**. The scan runs before `SafeZip` sees the file, so clamd unpacking the archive is the
  likely reason. Neither clamd's log nor the scan's own time was checked.
- Impact: up to 20 such requests an hour per person who holds `documents.import`. The scan runs before the import lane is
  entered, so the lane does not bound it. The effect on other people's uploads was not measured.
- Repro: `genzip.py`, then `imp.mjs <account> trial out/zipbomb_big.asice`.
- Suggestion: measure the scan alone; if it is the cause, lower clamd's `MaxScanTime` / `MaxScanSize`, or check the
  declared sizes of an ASiC container before the scan.

## Not tested, and why

The hourly limit left 20 processed requests, all spent on the two batteries. The commit probe began after them, got only 429
for 15 minutes and was stopped before the limit freed, so that nothing would be stored unattended.

- **Everything after a commit**: send, edit, delete, annul, register, file into a case, link (as `Annuls` too), annexes, the
  verification code and public page, the register, the download byte for byte, a second import of identical bytes, and
  reading by another person of the organization (`i.ivanenko`, `a.semeniuk`, `h.humeniuk` were not used).
- **Real signed samples**: present in the repository (`tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed`)
  but not used. So no mutated copy of a genuinely trusted signature was tried — the strongest honesty test available, and
  the main gap of this stream. `Valid` and `ValidNoTimeProof` were never reached, so nothing is known live about
  what an alteration does to them, nor about the national algorithms and the IIT library, which those samples might reach.
- **Chain and identity**: an impostor CA with the name of a listed one, certificates with AIA/CRL/OCSP addresses.
- **Time**: past or future signing time, untrusted or transplanted time-stamp tokens, false claims of a level.
- **Several signatures**: one good among forged ones, 100 and 101 signatures, the same signer twice, a counter-signature.
- **PDF**: no signed PDF and no PDF bomb was sent (nested arrays, Flate, `/Prev` loops, `/Length` to itself, encrypted,
  linearized, appended updates). Only one small unsigned PDF was, under another extension.
- **XML**: signature wrapping, XInclude, transforms, 257 references, UTF-16 and UTF-7.
- **ZIP**: overlapping entries, NUL in names, symbolic links, ZIP64, the place of `mimetype`, and the three cases that met 429.
- **Request**: 21 files, 120 MB and a byte, a mismatch of declared and sent, parallel trials, exhausting the lane, a cancelled
  request.

`scripts/s9/commit_lifecycle.mjs` is ready for the first group and needs three free imports of the hour.

## What was left in the stack

- **Documents: none.** All processed imports were trials.
- Account used: `b.vasylenko@odc.local` only (ordinary sign-ins, their audit entries, and the last sign-in if it has not yet
  expired). No lock was triggered.
- Limit reached: the hourly import limit of that account; it frees from about 02:07 UTC on 2026-12-28.
- Outside the cabinet: generated material with throwaway private keys in `/root/pen-state/s9/{mat,out}` on the WSL machine.
- The probe's container and a leftover search process, both started by this stream, were stopped.
