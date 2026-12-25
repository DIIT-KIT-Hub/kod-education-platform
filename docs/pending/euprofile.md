# Signature profile for documents that go to the EU

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md` and `docs/SIGNING.md`. Nothing here
was built or run yet.

## What was added

One choice of the author, «Для отримувачів у ЄС» (`SignatureInternational`), of a document and of a saved route. It makes every
signature of the route technically readable by European validation software. **It never says that the signature is recognized or
qualified in the EU**: that depends on the EU trust lists and on agreements between Ukraine and the EU, and no text of the cabinet
may promise it.

## Rules

- **Format and level** (`SignatureChain.IsInternational`): PAdES (a PDF) or ASiC-E with XAdES inside, at B-LT or B-LTA. CAdES,
  the XAdES and ASiC-S of an earlier version, and every other level are refused. What the request leaves out becomes PAdES for a
  PDF, else ASiC-E, at B-LT.
- **Algorithm**: every signature by an ECDSA or RSA key with SHA-2. `DocumentSignatureVerifier` refuses anything national (the
  key, the digest, the XML method, or a certificate named by a national digest beside an ECDSA key) before it asks the IIT
  library. The requirement travels in `SignatureEvidence.International`.
- **Turning it on annuls the signatures already made** (`AnnulmentReason.FormatChanged`): nobody asked those keys for an
  algorithm. Turning it off, or another of the two levels, keeps them.
- `null` in the update of a document keeps the choice; an older client therefore changes nothing.
- It is a part of the sent version, and annexes follow their main document (an annex that is no PDF gets ASiC-E).
- The signing session's `profile.international` tells the browser. The wizard, and the signing of several documents, stop once
  the key is read when it has no ECDSA or RSA certificate for signatures (`internationalCertificate`): nothing is signed, the
  statement of the taxpayer number neither. The worker then signs with that certificate alone, also when the container holds a
  ДСТУ 4145 one, which it prefers otherwise.
- The card, the sheet and the protocol name the profile. The public verification page does not: its fields are pinned.

## Columns (organization databases)

`documents.signature_international`, `document_sent_versions.signature_international`,
`saved_routes.signature_international`: `boolean NOT NULL DEFAULT false`. Nothing in the master.

## Contract

`SignatureProfileDto.international`, `DocumentVerificationDto.international`, `signatureInternational` in the forms of
`POST`/`PUT /api/v1/documents` and in the body of `POST`/`PUT /api/v1/saved-routes`. No new address, permission or setting.

| Code | Status | When |
| --- | --- | --- |
| `signature_algorithm_international` | 400 | a signature of such a document needs a national algorithm |
| `document_changed` | 409 | the author turned the choice on while the signature was being verified |

## Pitfalls and what is not verified

- There is no real ECDSA or RSA signature of the IIT library among the samples (all are ДСТУ 4145). To check with such a key:
  that the library signs with SHA-2, and that it names the certificate by a SHA-2 digest; by a national one the server refuses it.
- A time-stamp of the provider inside the signature may itself be by a national algorithm. It is not refused, and a European
  validator may then not confirm the time.
