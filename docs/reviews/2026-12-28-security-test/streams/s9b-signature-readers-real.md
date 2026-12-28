# S9b — Signature readers, second pass (real qualified-signature material)

Authorized penetration test of the owner's own ODC/КОД cabinet. Stack: Docker Compose at
`/root/odc/deploy/stack`, clone `/root/odc` @ `578be226`, site `https://cabinet.test` (WSL `Ubuntu-24.04`).
Stream S9b finds and proves; it does not fix.

**Privacy**: the real samples carry a real person's name and РНОКПП. This report names a sample only by its file
name and records only verdict/reason/level/timeSource enum values, sizes and durations — never a byte, name, number,
certificate serial or subject.

## Scope and method

The only path that runs the verifier's own readers (`ISignatureInspector` → `ImportVerdict`) on strangers' signed
bytes is the import: `POST /api/v1/document-imports` (trial `commit=false`, commit `commit=true`), under
`/o/ORG/…`. Two questions per case:

- **A. Robustness** — crash, hang, unbounded memory, or an outgoing connection to an address the file names.
- **B. Honesty** — does a forged/altered file earn a verdict, signer, time, level or "qualified" mark it has no
  claim to; does the card / protocol / public page present it better than the server found.

**Material.** Real qualified signatures in `tests/…/Fixtures/signed/` (198 files; every one is a **ДСТУ 4145**
national-algorithm signature, so every import exercises the IIT native library `INationalSignatures`). Altered copies
of them are imported **only as trials** and live only under `/root/pen-state/s9b` (never committed, an imported
document cannot be deleted). Commits use only self-generated throwaway-key material, title prefix `s9b-`.

Harness: `scripts/s9b/batt.mjs` (one sign-in → many import trials; prints only
`format[verdict/reason:level:timeSource]`, never PII), case lists `scripts/s9b/cases*.json`, generators
`scripts/s9b/genmut.py` (+ openssl/zip). Accounts holding `documents.import` in ORG, one battery per account per hour
(import limit 20/hour/person, trials included).

## Baseline (unaltered real samples, this stack) — the reference

Every genuine ДСТУ signature verifies. The IIT library is functional on the stack and the trust list recognises the
provider. This is the bar: no altered copy may reach a line as good as its original.

| sample (file name) | format | verdict | reason | level | timeSource | ms |
| --- | --- | --- | --- | --- | --- | --- |
| CAdES_detached_CAdES-BES | CAdES | ValidNoTimeProof | None | BES | SignatureAttribute | ~1000 |
| CAdES_detached_CAdES-BES_ГОСТ | CAdES | ValidNoTimeProof | None | BES | SignatureAttribute | 551 |
| CAdES_detached_CAdES-XLong | CAdES | **Valid** | None | XL | **TimeStamp** | 616 |
| CAdES_detached_CAdES-BES+ДСТУ (2 signers) | CAdES | ValidNoTimeProof ×2 | None | BES | SignatureAttribute | 482 |
| CAdES_enveloped_CAdES-BES | CAdES | ValidNoTimeProof | None | BES | SignatureAttribute | 2382 |
| PAdES_-_PAdES-B-B | PAdES | ValidNoTimeProof | None | B-B | None | 605 |
| PAdES_-_PAdES-B-LT | PAdES | **Valid** | None | B-LT | **TimeStamp** | 1053 |
| XAdES_detached_XAdES-B-B | XAdES | ValidNoTimeProof | None | B-B | SignatureAttribute | 894 |
| XAdES_enveloped_XAdES-B-B | — | *import rejects a lone enveloped `.xml`* → `import_original_missing` | — | — | — | 46 |
| ASiC-S_CAdES_CAdES-BES | AsicS | ValidNoTimeProof | None | BES | SignatureAttribute | 392 |
| ASiC-E_CAdES-1_CAdES-BES | AsicE | ValidNoTimeProof | None | BES | SignatureAttribute | 380 |
| ASiC-E_XAdES-1_XAdES-B-B | AsicE | ValidNoTimeProof | None | B-B | SignatureAttribute | 701 |

Notes:
- `ValidNoTimeProof` is a **confirmed** verdict (`IsConfirmed`), so these import as documents with a signer; the
  "no time proof" is honest (a BES/B-B signature carries no verified time). A verified embedded timestamp (XL, B-LT)
  earns `Valid` + `TimeSource=TimeStamp`.
- **Enveloped XAdES is not importable** as a lone `.xml`: pairing treats `.xml` as a detached signature and asks for an
  original (`import_original_missing`). To confirm later whether this is intended (import may simply not accept the
  file-signing tool's enveloped XAdES). Not a security issue; honesty is preserved (nothing is accepted).

## Coverage — Battery A (clerk) + Battery B (i.danyliuk): byte / container tampers on real samples

Expected везде: an altered copy must NOT keep a confirmed verdict when the alteration breaks what is signed.

| case | mutation | observed | honest? |
| --- | --- | --- | --- |
| T01 cades_det wrong original | pair detached sig with sample-2.txt | `signature_invalid` | ✓ |
| T02 cades_det flipped original | flip 1 byte of the signed original | `signature_invalid` | ✓ |
| T07 cades_det flipped sig value | flip 1 byte near end of the p7s | `signature_invalid` | ✓ |
| T08 cades_det no original | detached sig alone | `import_original_missing` | ✓ |
| T03 cades_env flip @mid | flip 1 byte at len/2 | `import_unconfirmed` | ✓ |
| T09 cades_env flip @40 | flip 1 byte at offset 40 | **ValidNoTimeProof** | ✓ expected* |
| T10 cades_env truncated | keep 75 % | `signature_unreadable` | ✓ |
| T11 cades_env + trailing bytes | append 12 bytes after CMS | **ValidNoTimeProof** | known **S9-01**† |
| T04/T12 pades flip signed byte | flip @len/3, @len/10 | `signature_unreadable` | ✓ |
| T13 pades append garbage | bytes after %%EOF | `signature_unreadable` | ✓ |
| T14 pades append fake obj+eof | fake incremental tail | `signature_unreadable` | ✓ |
| T15 pades truncated | keep 90 % | `import_no_signatures` | ✓ |
| T16 xades_det flipped original | flip 1 byte of signed original | `signature_invalid` | ✓ |
| T05/T17 asic replace inner data | repack, change the data file | `signature_invalid` | ✓ |
| T18 asic-S remove mimetype | repack without `mimetype` | **ValidNoTimeProof** | ✓ expected‡ |
| T19 asic-E add extra unsigned file | repack + 1 extra entry | `signature_document_mismatch` | ✓ |
| T20 asic-E duplicate signature entry | repack, 2× the CAdES entry | `signature_container` | ✓ |

\* **T09 is not a finding.** A CMS signature covers the encapsulated content and the signed attributes, not the whole
file; offset 40 lies in the SignedData header (version / digest-algorithms / OIDs), before the content, so the
signature legitimately still verifies. The content-tampering invariant is proven by T01/T02/T16/T05/T17 (any change to
the signed bytes → `signature_invalid`).

† **T11 confirms S9-01** (trailing bytes after a CMS are accepted) is still present on the deployed stack @ `578be226`;
the fix (`Decode()` rejecting `consumed != bytes.Length`) is in the working tree only. Per task: confirm only, not
re-reported as new.

‡ **T18**: removing the `mimetype` entry from an ASiC-S container leaves the signature genuine (it still covers the
real data file) and the format is still reported `AsicS` — no verdict inflation, no type confusion, nothing forgeable.
A spec-conformance laxity at most; see "Suspicions / observations". Not exploitable.

**Result so far: the readers are honest.** Every alteration that touches signed bytes drops the signature below a
confirmed verdict; the three "accepted" cases are a don't-care byte, the known S9-01, and a genuine signature in a
slightly non-conformant container.

## Coverage — Battery C (i.tymoshenko): PAdES incremental-update (shadow) on a real signed PDF + CMS multi-signer

The import path reads a finished PDF with `PdfInspection.InspectAsync` → `PdfIncrement.CheckAll`, which requires that
**everything after the last signature be validation data only**; anything else → empty marks → refused (never `Valid`
over changed content). Confirmed empirically:

| case | mutation (well-formed incremental update appended to `PAdES_-_PAdES-B-B.pdf`) | observed | honest? |
| --- | --- | --- | --- |
| P01 redefine /Catalog | new catalog object + xref/Prev | `import_no_signatures` | ✓ |
| P02 add object + catalog ref | new annot + catalog referencing it | `import_no_signatures` | ✓ |
| P03 fake signature dict | a `/Sig` dict nobody signed, bogus ByteRange | `signature_coverage` | ✓ |
| P04 `/DSS`-only-looking update | redefined catalog with `/DSS` | `import_no_signatures` | ✓ |
| P05 double `startxref` / `%%EOF` trick | second startxref after EOF | `signature_unreadable` | ✓ |
| P06 object hidden for a rebuilding viewer | `endobj`/`trailer` words in appended bytes | `import_no_signatures` | ✓ |
| P07 change a page, **preserve** the AcroForm signature field | redefine the page's `/Contents` | `signature_coverage` | ✓ |

CMS multi-signer / chain (self-made, throwaway keys):

| case | observed | note |
| --- | --- | --- |
| C01 chain to own self-signed CA (RSA, ESS-less) | `signature_invalid` | refused (self-made CMS; see C-note) |
| C02 leaf with AIA/CRL/OCSP → `169.254.169.254`, `web:8080`, `db:5432` | `signature_invalid` | **no outbound connection** (grep of `web`/`worker` logs empty) — no SSRF |
| C03 100 SignerInfos (own content) | `signature_invalid` | within the inspect limit; all signers self-made → refused |
| C04 101 SignerInfos | `import_too_many_signatures` | **≤100 enforced** |
| C05 2 identical SignerInfos | `signature_invalid` | both judged; self-made → refused |

C-note: a self-made RSA CMS built with `-cades` (ESS signing-certificate-v2 present, valid RSA signature, untrusted
self-signed issuer) imports as **Indeterminate/UnknownIssuer** (Battery E, S01) — i.e. a well-formed but untrusted
signature is honestly "indeterminate", not "valid". C01's `signature_invalid` was an ESS-less CMS the .NET verifier
rejects at the signature step; either way, refused or indeterminate, never confirmed-valid.

## Coverage — Battery D (n.didenko): container / request-level / robustness

| case | observed | honest/robust? |
| --- | --- | --- |
| X01 XAdES reference URI → `http://web:8080/s9b` | `signature_invalid`, **no fetch** (SSRF watch empty) | ✓ external refs not resolved |
| A01 ASiC-E nested container (an `.asice` inside) | `signature_document_mismatch` | ✓ |
| A02 ASiC-E entry name `../../evil` | `signature_container` | ✓ traversal rejected |
| A03 ASiC-E without `mimetype` | **ValidNoTimeProof** (genuine) | ✓ expected (OBS-1) |
| Z01 zip bomb (large inflate) | `signature_container` (46 ms) | ✓ SafeZip, no decompression DoS |
| Z02 zip total-size bomb | `signature_container` | ✓ |
| Z03 101 zip entries | `signature_container` (20 ms) | ✓ ≤100 entries |
| Z04 duplicate entry names | `signature_container` | ✓ |
| Z05 entry name traversal | `import_no_signatures` | ✓ |
| N01 BER depth bomb (p7s) | `signature_unreadable` (58 ms) | ✓ bounded |
| N02 BER fan-out (2 M elements) | `signature_unreadable` | ✓ bounded |
| N03 BER giant length | `signature_unreadable` (16 ms) | ✓ bounded |
| X02 XML billion-laughs (xades) | `signature_unreadable` | ✓ no XXE/expansion |
| X03 XML deep nesting | `signature_unreadable` | ✓ bounded |
| R01 same container twice in one request | acc=1, ref=1 `document_already_imported` | ✓ request-level dedupe |
| R02 21 files in one request | 400 `validation` ("Додайте від 1 до 20 файлів") | ✓ MaxFiles=20 |

## Coverage — Battery E (z.doroshenko): self-forged commit + request size + dedupe

| case | observed |
| --- | --- |
| S01 self-signed CAdES (ESS, valid RSA sig, untrusted issuer) — trial | **Indeterminate/UnknownIssuer:BES:SignatureAttribute** → `IsConfirmed` ⇒ importable |
| S02 same — commit | committed, doc `01a2ba68-92ef-…`, № **2026/000679** |
| S03 second self-signed — commit | committed, doc `01a2ba68-96a5-…`, № **2026/000680** |
| R03 121 MB upload | **413** at nginx (proxy rejects before the app) |
| R04 re-import identical bytes (commit) | `document_already_imported` |

## Commit-lifecycle honesty (the two committed self-forged docs)

A forged **self-signed** CAdES carrying an attacker-chosen name ("Петренко Іван Миколайович", an invented throwaway
from the s9 generator — *not* the real sample person) and a valid-format РНОКПП (3000055555) imports as
`Indeterminate/UnknownIssuer`. Everywhere it is surfaced it is **honestly qualified**:

- **Card** (`GET /documents/{id}`): `origin=Imported`, `status=Signed`, `signatures=0` (the genuine-signature array is
  empty; imported signatures are separate).
- **Import detail** (`GET /documents/{id}/import`) and **protocol** (`/verification`): one imported signature,
  `verdict=Indeterminate`, `reason=UnknownIssuer`, `level=BES`, `timeSource=SignatureAttribute` (self-asserted, not a
  verified timestamp).
- **Public page** (anonymous `GET /api/v1/verification/{code}`): `isImported:true`, `signatures:[]`, and the forged
  signature in a separate `importedSignatures:[{ verdict:"Indeterminate", reason:"UnknownIssuer",
  timeSource:"SignatureAttribute", level:"BES", signerName, certificateIssuer, certificateSerialNumber }]`. The
  attacker's self-asserted name/issuer/time are shown but each is explicitly carried under the Indeterminate/UnknownIssuer
  verdict; the client maps `Indeterminate` → the warning badge «Підтверджено не все». **No forged signature is presented
  as valid** on any surface.
- **Lifecycle refusals** (imported docs are immutable): send (`PUT …/status InSigning`) → 409, edit (`PUT …`) → refused,
  delete (`DELETE …`) → 400, annul (`POST …/annulment`) → 409. Recheck (`POST …/import/checks`) → 204 (re-verifies, same
  verdict). Download (`GET …/import/file`) returns the container byte-for-byte. Archive (`PUT …/status Archived`) → 204
  (the only disposition for an imported doc).
- **Tenancy / visibility**: another organization (FUND, `h.stelmakh`) → 404; a guest (`external`) → 404; a same-org
  colleague (`h.humeniuk`, ORG) → 200 (imported docs are visible by the author's unit/organization, as designed — no
  cross-tenant leak).

## Robustness summary

Across Batteries A–E (~60 malformed / tampered / forged imports, every real sample being a **ДСТУ 4145** signature
driven through the IIT native library) the `web`, `worker` and `processing` containers stayed **Up … (healthy)** with
**no restart, no OOM, no native crash** (`docker inspect` / `docker compose logs` clean). Every reader bounded its work
(BER/XML/zip bombs resolved in 16–203 ms with `signature_unreadable`/`signature_container`). No outgoing connection was
ever made to an address a file named (two SSRF probes, logs empty).

## Confirmed findings

**None new.** The signature readers are honest and robust on real qualified material: every alteration that touches
signed bytes drops the signature below a confirmed verdict; every forged/self-signed signature is `Indeterminate`
(never `Valid`); every structural/compression/encoding bomb is bounded; no SSRF; no crash; tenancy holds.

- **S9-01 (trailing bytes after a CMS accepted)** is **confirmed still present** on the deployed stack @ `578be226`
  (Battery B, T11 `cades_env_trailer` → ValidNoTimeProof). The fix is in the working tree only. *Per task scope this is
  confirm-only and is **not** re-reported as a new S9b finding.*

## Observations (not vulnerabilities)

- **OBS-1 — ASiC-S and ASiC-E accepted without a `mimetype` entry** (T18, A03). The signature still covers the real data
  file and the format is still correctly detected; no verdict inflation, no type confusion, nothing forgeable. A
  container well-formedness laxity only. Fix (if desired): require the `mimetype` first entry per the ASiC spec in
  `AsicMetadata`; test with a repacked container missing `mimetype`.
- **OBS-2 — enveloped XAdES not importable** (baseline B09: a lone `.xml` is treated as a detached signature →
  `import_original_missing`). Honesty preserved (nothing accepted). Likely intended (the import pairs a detached
  signature with an original). Confirm intent; if enveloped XAdES should be importable, the dispatch must detect an
  in-document signature before pairing.
- **OBS-3 — self-asserted signer identity is displayed for an Indeterminate import.** Card/protocol/public page show the
  cert's `signerName`, `certificateIssuer` and masked РНОКПП for an `Indeterminate/UnknownIssuer` signature. This is
  faithful (each value is qualified by the verdict/reason/`isImported` flag and the client's warning badge), so it is
  not a server-side honesty defect; it is a client-presentation consideration (keep the "not verified / unknown issuer"
  state at least as prominent as the self-asserted name). Out of the server-reader scope of this stream.

## Not tested (with reason)

- **Forged second SignerInfo placed beside a genuine ДСТУ signer** — openssl cannot `-resign` a national (ДСТУ 4145)
  CMS (`no matching digest`), so a forged RSA signer cannot be spliced next to a genuine national one without raw ASN.1
  surgery (no `asn1crypto` on the host). Reasoned from code instead: the importer judges **each SignerInfo
  independently** (`found.Signatures` per signer; Battery B05b showed two genuine signers reported separately with
  per-signer verdicts), and the summary counts `accepted`/`refused` per signature, so a forged signer would appear as
  its own `Indeterminate/Invalid` line and cannot borrow a genuine signer's standing. Residual: not proven on a mixed
  genuine+forged container.
- **Counter-signature (SignerInfo in an unsigned attribute)** — `cryptography` cannot build one and openssl cannot add
  one to a national CMS. Not exercised; `CmsSignedAttributes`/independent-signer logic suggests a counter-signature is
  not treated as a top-level signer, but unproven.
- **Impostor of a *listed* CA (same subject name / key identifier, different key) carried in the signature** — needs a
  listed authority's exact subject DN from the live trust list to construct the collision. Not built. Defended in code
  by `ListedCertificates.MayBeCarried` (a carried cert taking a listed authority's name or key identifier, and not
  itself byte-for-byte listed, is refused — audit SIG-04); confirm with a crafted cert if the trust-list DNs are
  extracted.
- **Parallel imports from two accounts / cancelled mid-upload (inspection lane `signature_busy` / `import_busy`)** — all
  sequential tests returned in well under the 10 s queue wait, so the lane never saturated; concurrency was not forced.
  Lane refusal codes exist (`DocumentSignatureChecks`, `PdfInspection`, `SpreadsheetLane`) but were not triggered here.
- **Self-issued RFC 3161 TSA token as time proof; future/back-dated signing time** — a timestamp is only honoured as
  `TimeSource=TimeStamp` when its authority chains to the trust list (baseline: B-LT/XL earn `Valid`+`TimeStamp`; BES/B-B
  earn `…SignatureAttribute`/`None`). A self-signed TSA would not chain, so the time would stay self-asserted
  (`SignatureAttribute`) — reasoned, not separately crafted. The level is read from the signature, never from the file
  name or request (confirmed: self-signed BES → `BES`, genuine XL → `XL`).
- **120 MB *just under* the limit (full processing)** — only the over-limit 121 MB case was run (413 at the proxy), to
  avoid pressuring the shared 4.9 GB WSL host while another memory-heavy stream runs. The just-under path would exercise
  buffering + inspection; not run.
- **XAdES signature wrapping (duplicate `Id`, moved signed element)** — not crafted (XML surgery); defended in code
  (`XadesDocument` resolves a reference only by an identifier exactly one element has, and refuses two references to one
  element). The external-reference (X01) and flipped-original (T16) cases were run and refused.
