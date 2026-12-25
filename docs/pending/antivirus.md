# A malware scan of the uploads

Notes for merging into `CLAUDE.md`, `docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`, `docs/OBSERVABILITY.md`,
`docs/threat-model.md` and `docs/INCIDENT-RESPONSE.md`. Nothing here was built, run or tried on a real clamd yet.

## What was added

`src/ODC.Platform/Infrastructure/Scanning`: a file a person sends is given to a ClamAV daemon before it is stored. While
`Storage:Antivirus:Host` is empty (the default) nothing changes: the file is not even read.

- `IFileScanner`: `ClamAvScanner` (TCP, `zINSTREAM`, a connection per file) or `NoScanner`.
- `UploadScan.RefuseAsync(upload, kind, trail, ct)`: the one call of an upload path. It returns the refusal or null, leaves
  the stream where it was, audits, counts and logs.
- `AntivirusHealthCheck`: `/health/ready` is degraded while a configured scanner does not answer `zPING`.

## Upload paths

| Path | Kind in the audit | Trail |
| --- | --- | --- |
| a new document or annex; a new file of either | `document` | organization |
| a signature of a document (one or several documents) | `signature` | organization |
| a file kept by the signing tool: the signature and every signed file, also when the originals are not kept | `signed-file` | organization |
| the signed statement of a taxpayer number (kept as evidence) | `tax-number-signature` | platform |
| files and photos of a chat message | `chats` | organization |
| files and photos of a request | `tickets` | platform |
| an image or a cover of the news | `news-image` | platform |
| a profile photo | `profile-photo` | platform |
| a spreadsheet of an import, the trial run too | `import` | organization |

Images are scanned as they came, before libvips reads them.

Not scanned:

- files stored before the scanner was turned on, and files forwarded in a chat (the same stored file);
- the contents of archives and documents protected by a password: clamd cannot open them and answers OK, unless its
  `AlertEncrypted` is on, which refuses every such file;
- what is encrypted in any other way, and malware ClamAV has no signature of;
- messages of the signing relay and reports of the browser (nothing is stored), the trust list (it has its own checks).

## Rules

- A new upload path calls `UploadScan.RefuseAsync` after its cheap checks (size, type, `FileSignatures`, the reservation of
  the space) and before the file is processed or stored; never inside a transaction or while holding a lane.
- Only the exact answer `stream: OK` to a file sent whole makes it clean. Everything else is malware or "not scanned".
- The person never sees the name of the malware; the audit entry never holds the name of the file.
- The audit entry is written in a scope of its own, since the refused command saves nothing.

## Settings (`Storage:Antivirus`, checked at the start)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Host` | empty | host name or address of clamd, without a scheme or port; empty: no scan |
| `Port` | 3310 | its TCP port |
| `TimeoutSeconds` | 30 (5–300) | the connection (at most 5 s), the file and the answer of one scan together |
| `MaxConcurrentScans` | 4 (1–256) | scans at once per server; the others wait up to 10 s, then count as not scanned |
| `MaxScanMegabytes` | 100 (1–4096) | a larger file counts as not scanned; keep it above the largest upload |
| `WhenUnavailable` | `Refuse` | `Refuse`: 503 and nothing is stored; `Accept`: stored, audited and logged |

**The choice of `WhenUnavailable`.** With `Refuse`, no document, signature, photo or attachment is taken while clamd is down,
restarting or overloaded: signing stops with it. With `Accept`, work goes on and a file nobody scanned may be stored; a
person who fills every scan can have a file let through. Every such file is audited (`storage.upload-not-scanned`), and
every start outside Development warns. Malware that was found is refused either way.

The largest uploads are 25 MB (documents, attachments), 40 MB (signatures) and, in the signing tool,
`Signing:SignedFiles:MaxFilesMegabytes` plus 4 MB (64 MB by default). After raising that limit raise `MaxScanMegabytes` and
the limits of clamd too.

## Running clamd

ClamAV asks for 3–4 GB of memory: the signatures take more than 1 GB, and twice that while they are reloaded.

Container (the image runs `freshclam` beside `clamd`; pin a version, keep the signatures in a volume):

```bash
docker run -d --name clamav --restart unless-stopped \
  --publish 127.0.0.1:3310:3310 \
  --mount source=clamav-db,target=/var/lib/clamav \
  clamav/clamav:1.5_base
```

Package (Debian, Ubuntu): `clamav-daemon` and `clamav-freshclam`; the package listens on a Unix socket only, so
`/etc/clamav/clamd.conf` needs a TCP address (where systemd activates the socket, its unit decides instead):

```
TCPSocket 3310
TCPAddr 127.0.0.1
StreamMaxLength 100M
MaxFileSize 100M
MaxScanSize 400M
```

- **Never leave out `TCPAddr`**: clamd then listens on every address. Its protocol has no sign-in and no encryption, so
  whoever reaches the port can use or stop it, and whoever is on the way reads the files. Keep it on this machine or in a
  closed network or tunnel between the two servers.
- `StreamMaxLength` not below `MaxScanMegabytes`: a longer file is not scanned (503 with `Refuse`).
- `MaxFileSize` not below `MaxScanMegabytes` either: a file above it is **answered OK without a scan**. `AlertExceedsMax yes`
  makes clamd report it as `Heuristics.Limits.Exceeded`, which the cabinet refuses as malware; large honest archives too.
- `MaxThreads` (10) not below `MaxConcurrentScans` times the number of servers.
- `freshclam` must run and reach the mirrors: old signatures find old malware. The cabinet does not check their age;
  watch the log of `freshclam` or `clamdscan --version`.
- To try it, upload the EICAR test file as `.txt` to a chat with yourself and a colleague: it must be refused.

## Error codes

- 400 `file_infected`: «Файл містить шкідливий код і не може бути збережений.»
- 503 `scanner_unavailable`, `Retry-After: 30`. The client shows both through `describeError`.

## Audit actions, metric, log

- `storage.malware-refused`: kind, size, SHA-256, name of the malware.
- `storage.upload-not-scanned`: kind, size, reason; only with `Accept`.
- `odc.files.scanned` with `odc.outcome` = `clean`, `infected`, `unavailable`.
- A warning per refused file, and an error at most once a minute while files are not scanned, with the host and port only.

No change of the database.

## Lines for the threat model

Replace the accepted risk «No antivirus scans the uploads» with:

| Threat | What stops it | Tests |
| --- | --- | --- |
| An uploaded file carries malware for whoever downloads it | with `Storage:Antivirus` every upload is scanned by clamd before it is stored, and one that is not scanned is refused by default; the allow-list, the content signatures and the downloads stay | `UploadScanTests`, `DocumentMalwareTests`, `AttachmentMalwareTests`, `ImportMalwareTests`, `PhotoMalwareTests` |
| A stranger answers for clamd or reads the files on the way | the protocol protects nothing: loopback or a closed network only (operator) | — |
| A broken or hostile scanner holds the uploads or fills the memory | one deadline per scan, a bounded lane, chunks of 64 KB, an answer of at most 1 KB, its text cut and cleaned before the log | `ClamAvScannerTests` |

Residual: the scan is off until the operator configures it; password-protected files, files stored earlier and unknown
malware pass; clamd parses hostile files with native code, so it runs under an account of its own, without access to the
cabinet's files or databases. New trust boundary: the cabinet to clamd. New asset in transit: the content of the uploads.

## Lines for the incident guide (Ukrainian, `docs/INCIDENT-RESPONSE.md`)

| Сигнал | Де | Поріг | Що це може бути | Далі |
| --- | --- | --- | --- | --- |
| `storage.malware-refused` | журнал організації або платформи | 1 — подивитися, 3 від однієї людини за годину — тривога | заражений комп'ютер людини або захоплений обліковий запис | перевірити комп'ютер; Г, якщо людина файлу не надсилала |
| `storage.upload-not-scanned`; `odc.files.scanned` з `odc.outcome="unavailable"` | журнал; метрика | понад 0 | clamd не відповідає або перевантажений | служба clamd, пам'ять, `freshclam`; збережені без перевірки файли перевірити |

To the reasons of a degraded `/health/ready`: «не відповідає антивірус».
