# CLAUDE.md — services/validation (the European validation service)

A process of its own that checks a signed file by the trusted lists of the EU with EU DSS 6.5.2 (the European Commission's
library, Java, LGPL 2.1) and answers with what DSS concluded and its two reports: the validation report of ETSI TS 119 102-2
(XML) and the simple report as a PDF. It has no database, no key of the cabinet and no memory of anything but the lists. The cabinet
uses it only with `Validation:Url`: for imported documents (module Documents, `EuropeanChecks` of `Documents/Import`) and, when
`Documents:External:European:Enabled`, for the trust in the certificate of an invited signer from the EU (`EuropeanSignatureVerifier`, ADR 0015); why it
exists and why in Java: ADR 0014 (`docs/adr/0014-european-validation-service.md`), how it is deployed: `docs/STACK.md`, `docs/DEPLOYMENT.md`.

```bash
mvn -B -s services/validation/settings.xml -f services/validation/pom.xml verify      # JDK 21, Maven 3.9+; asks Maven Central alone
# The image, from the root of the repository (linux/amd64):
docker build -f services/validation/Dockerfile -t odc-validation:trial .
```

## Rules

- **It concludes nothing of its own.** An indication, a sub-indication and a qualification are DSS's words, passed on as they are, and
  no text of this service or of the cabinet turns them into a claim ("recognized", "valid in the EU", "qualified"). The cabinet
  shows them as the report's conclusion and never takes an imported signature for one it accepted.
- **A signature of a route may rest on an answer** (ADR 0015): the cabinet trusts the certificate it found in the file only when every
  signature with that `certificateSha256` is `TOTAL_PASSED` and `QESig`, and a time-stamping service only by `PASSED` and `QTSA`. So the
  digest of a certificate is of the very certificate DSS judged (`DocumentValidation.digestOf`: its bytes, never a name or a key), a
  signature DSS found no certificate for has none, and a time-stamp DSS did not conclude on is written as `INDETERMINATE`. Never
  leave a signature or a time-stamp out of the answer: what is missing is not counted against the certificate.
- **Trust comes from the trusted lists alone** (`TrustedLists`): the list of lists at its fixed address, checked against the
  certificates of the Official Journal (`src/main/resources/anchors/eu-official-journal.txt`), and the national lists it names, each
  checked against the certificates named there. A list with a wrong signature or an overdue next update gives no trust.
  A new publication in the Official Journal means new certificates **and** the new address `OFFICIAL_JOURNAL`: compare the
  fingerprints with the publication by eye, never take them from a list or from DSS alone.
- **Nothing a file names is fetched but through `PublicDataLoader`**: http and https on ports 80 and 443, public addresses only
  (checked after the name was resolved, redirects too), with limits of time and size. DSS has defaults of its own for missing certificates
  (`NativeHTTPDataLoader`), revocation and lists: a new source of DSS is always given this loader.
- **Strangers' XML**: DSS reads it through its own secure builders (`DocumentBuilderFactoryBuilder`: no DTD, no external entities or
  schemas; `TransformerFactoryBuilder`: secure processing, no external stylesheet). Never read a file here with another parser, and
  never let `xalan` into the class path (the pom forbids it): it would take the JDK's transformer's place without those limits.
- **The log never holds what a file says**: not its name, a signer, an address found in it or the message of an exception
  (`ClefEncoder` writes types and places). DSS's own loggers are off but for the trusted lists, which are public (`LogFile`).
- **One way in** (`ValidationServer`): port 8443, a client certificate of the configured authority with an allowed common name
  (`ClientGate`, the rules of the class of that name in `src/ODC.Processing.Core`), asked in the handshake and again for every request;
  `/health/*` is no exception. HTTP/1.1: the server is the JDK's own, which knows no HTTP/2 and brings no library along.
- A body is kept only by whoever holds a place, after its length was checked. **A request that is refused still has its body read and
  thrown away** (`discard`: the lists are not loaded, no place is free, the two lengths do not fit, a body of up to twice the limit): the
  JDK's server closes a connection over bytes nobody read, and the client then gets no answer at all. A validation that outlived its
  deadline keeps its place until DSS lets go of it.
- **One PDF at a time, with the fonts proven** (`PdfReport`): FOP gets its configuration through `FopConfParser` (handed to the builder
  directly, it resolved our fonts by its default resolver and drew nothing), the constructor draws an empty report before the server
  listens, `draw` is synchronized and refuses a PDF that does not hold the Liberation font. First reports drawn at once left the
  factory without its fonts for good, and every later PDF came in Helvetica without Cyrillic.
- After a restart the lists on the disk are read and checked again, some half a minute: `/health/live` answers at once,
  `/health/ready` and the validations only then (503 `lists-unavailable` meanwhile).
- The versions are written out in `pom.xml`, Maven Central is the only source (`settings.xml`). DSS changes its policy and its
  cryptographic rules with a release, so the same file may get another conclusion after an update: say so in the release notes.
- A setting it refuses, a missing certificate or font ends the start with exit code 2, without repeating what a file holds.
- Tests are JUnit without the network: the gate, the addresses, the requests that are refused (a large body still being sent too), the
  shape of the answer, and the PDF with its fonts, alone and several at once (skipped on a machine without the Liberation fonts, so
  the image's own build skips them and CI, which installs the fonts, runs them). No test validates a real file: that was tried by
  hand with the real lists (`docs/OPEN-QUESTIONS.md`).

## Protocol v1

| Request | Headers | Answer |
| --- | --- | --- |
| `POST /v1/validations`, the signed file as the body and right after it, when it was signed apart, the original | `ODC-Signed-Length`: how many bytes are the signed file | 200 `application/json`, below |
| `GET /health/live` | — | 200 |
| `GET /health/ready` | — | 200 once the lists are loaded and not older than `Lists:MaxAgeHours`, else 503 |

```json
{
  "signatures": [{
    "signatureSha256": "…", "certificateSha256": "…", "indication": "TOTAL_PASSED", "subIndication": "…", "qualification": "QESig",
    "signer": "CN=…", "issuer": "CN=…", "serialNumber": "123", "signingTime": "2027-01-02T03:04:05Z",
    "timeSource": "TimeStamp | Claimed | None", "level": "PAdES-BASELINE-LT",
    "timestamps": [{ "certificateSha256": "…", "indication": "PASSED", "qualification": "QTSA", "time": "2027-01-02T03:04:05Z" }]
  }],
  "listsAt": "2027-01-02T00:00:00Z", "etsiReport": "<base64>", "pdfReport": "<base64>"
}
```

What DSS did not find is left out; `timestamps` is always there, empty without one. `signatureSha256` is the digest of the signature's value,
by which the cabinet finds its own signature; `certificateSha256` the SHA-256 of the signer's certificate (of a time-stamp: of its service's),
lower-case hexadecimal. A request may carry `ODC-Trace-Id` (32 lower-case hexadecimal digits). An answer without a result names the reason in
`ODC-Outcome`:

| Status | `ODC-Outcome` | What the cabinet makes of it |
| --- | --- | --- |
| 422 | `not-signed`, `too-slow`, `failed` | the check could not be made for this file |
| 503 with `Retry-After` | `busy`, `lists-unavailable` | the check was not made; the document may be checked again |
| 400 `invalid-request`, 403 (a stranger), 411, 413, anything else, no answer | — | the same |

The file's name is never sent. A change of the protocol is deployed on both sides together.

## Settings (`Section__Key` in the environment)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Tls:CertificatePath`, `Tls:KeyPath`, `Tls:ClientAuthorityPath` | empty | PEM files, all needed; the key as PKCS#8 |
| `Tls:AllowedClients` | `odc-web` | common names; the web process imports |
| `Lists:Folder` | `/var/cache/odc/lists` | the trusted lists, the only state; may be emptied |
| `Lists:AnchorsPath` | empty: those built in | a PEM file with the certificates of the Official Journal, after a new publication |
| `Lists:RefreshHours`, `Lists:MaxAgeHours` | 6 (1–24), 72 (2–720) | how often the lists are asked for; how old the last whole refresh may be |
| `Validation:Concurrent`, `DeadlineSeconds`, `MaxMegabytes` | 2 (1–16), 40 (5–300), 100 (1–200) | validations at once, the time and the body of one |
| `Reports:FontFolder` | `/usr/share/fonts/truetype/liberation` | the fonts of the PDF |
| `Logs:FilePath`, `RetainedFiles`, `MaxFileMegabytes` | empty (the image: `/var/log/odc/validation-.log`), 14, 50 | CLEF with `Service=validation`; the console always |

**What remains**: whoever takes the service over reads the files under way and can answer with false conclusions. About an imported document no
route, signature or right in the cabinet depends on them; with signers from the EU switched on (off by default), a false conclusion together with a
certificate that carries the right identifier signs a route as that invited person (ADR 0015, `docs/threat-model.md`). The service asks authorities about the certificates of a file, so they learn that somebody
checks it. The memory of the process is not marked as the .NET services mark theirs (`prctl`): the flags of the image and the
container's limit of core files stand in its place.
