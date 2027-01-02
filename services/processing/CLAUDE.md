# CLAUDE.md — services/processing (the processing service)

A process of its own that parses other people's files for the cabinet: images become AVIF (libvips), .docx files PDFs
(LibreOffice), the text of scans is recognized (Poppler and Tesseract), and the rows of XLSX and CSV tables to import are
read (`ODC.Processing.Core/Workbooks`). A bug in any of them then meets a process
without a database, keys of the cabinet or a way out. It has
its own solution (`ODC.Processing.slnx`) and the versions, analyzers and conventions of the repository's root. The
cabinet uses it only with `Processing:Url` (`src/ODC.Platform/Infrastructure/Processing`); how it is deployed:
`docs/STACK.md`.

```bash
dotnet build services/processing/ODC.Processing.slnx -c Lead
dotnet test services/processing/tests/ODC.Processing.Tests -c Lead --no-build
# The image, from the root of the repository (linux/amd64):
docker build -f services/processing/Dockerfile -t odc-processing:trial .
```

## Rules

- **Of the cabinet it references `src/ODC.Processing.Core` alone** (`ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_libraries`).
  The leaf library holds the encoding, the launch of the converter, the lanes, the protocol and the pinned authority: a
  change of a limit or a header is made there once, for both sides.
- **One way in** (`Hosting/ProcessingApplication`): port 8443, HTTP/2, a client certificate of the configured authority with
  an allowed common name (`ClientGate` of `ODC.Processing.Core`, which the cabinet's authentication server uses too, asked in the handshake and again by `RequestGate`). `/health/live` is no exception.
  No setting or variable opens another listener. Without its certificates it does not start (exit 2).
- **A body is read only by whoever holds a turn**, after its length was checked (`Refusals.HasLength`). Another kind of work
  is a route and limits in the leaf library, an endpoint with a lane of its own here (as `Recognition/`), a method over
  `ProcessingClient` in the cabinet — and a check of the answer there.
- **The cabinet trusts nothing this service answers**: never move a check of a result here in place of the cabinet's.
- The log holds who asked, the address, the length, the status and the time: never a file's name or content. A header
  reaches it only when it has the exact form of a trace.
- Files of a conversion or a recognition lie in a folder of its run under `Conversion:WorkFolder` or
  `Recognition:WorkFolder`, deleted after it; the start empties the service's folder there.
- **Its memory is written to no file**: `Program` calls `MemoryDumps.Disable` first (`ODC.Processing.Core`), like the cabinet, so a
  crash of a parser leaves no dump with the files of people under way (`ODC_ALLOW_MEMORY_DUMPS=true` turns that off).
- **No network, no secret but its TLS key**: it calls nobody, and its container has an internal network alone. A setting
  that names another server or holds a password does not belong here.
- Tests (`tests/ODC.Processing.Tests`) run the real service on a free port with certificates made in memory, and compare it
  with the library on `tests/fixtures/processing` (written by `generate.mjs` there). Scripts stand in for LibreOffice,
  Tesseract and Poppler; one test of the recognition runs the real programs (CI installs them, elsewhere it is skipped).

## Protocol (`src/ODC.Processing.Core/Protocol`)

| Request | Headers | Answer |
| --- | --- | --- |
| `POST /v1/images`, the file as the body | `ODC-Image-Kind: avatar\|news\|chat`; optionally `ODC-Image-Area: left,top,width,height`, fractions | 200 `application/vnd.odc.renditions` (`RenditionFrame`): `ODCR`, then version (1), width, height, length of the main file and of the thumbnail (32 bits each, big-endian), then both files |
| `POST /v1/conversions/docx-to-pdf`, the file as the body | — | 200 `application/pdf` |
| `POST /v1/recognitions`, a PDF or an image as the body | optionally `ODC-Max-Pages: 3`, never above the service's own limit of one request, and `ODC-First-Page: 51`, the page to begin with; anything but a whole number from 1 is passed over | 200 `application/vnd.odc.text` (`RecognitionFrame`): `ODCT`, then version (2), pages read, whether something of them was left out, the page another request goes on with or 0 (32 bits each, big-endian), then the text in UTF-8, a form feed between the pages |
| `POST /v1/workbooks`, an XLSX or CSV file as the body | `ODC-Table-Kind` (which of the two), `ODC-Table-Size: rows,columns` (the most the caller takes) | 200 `application/vnd.odc.table` (`TableFrame`, `ODCW`, version 1): the number of the first row and the rows |
| `GET /health/live` | — | 200 |

Every request may carry `ODC-Trace-Id` (32 lower-case hexadecimal digits); anything else there is ignored. An answer
without a result names the reason in `ODC-Outcome` (`ProcessingOutcomes`):

| Status | `ODC-Outcome` | What the cabinet makes of it |
| --- | --- | --- |
| 422 | any, of a recognition | the scan is left alone (`unrecognized`) |
| 422 | `not-an-image` | an image that cannot be read |
| 422 | `too-complex` (pixels or time) | 400 `image_too_complex` |
| 422 | `failed` | 503 `conversion_failed` |
| 422, of a table | `not-a-table`, `table-too-large`, `table-too-wide`, `too-many-rows`, `formula`, `hidden-sheet`, `hidden-cells`; `ODC-Cell` names the cell | a 400 that tells what to do with the file |
| 503 with `Retry-After` | `busy` | 503 `image_busy`, `conversion_busy` or `import_busy`; a scan waits 5 minutes |
| 400 (headers), 403 (a stranger, or one not in `Workbooks:AllowedClients`), 411 (no length), 413 (too long), anything else, no answer | — | 503 `processing_unavailable` |

A change of the protocol is deployed on both sides together: there is one version and no negotiation.

## Limits

| Limit | Value | Where |
| --- | --- | --- |
| an image, a document, a PDF | 25 MB each | `ProcessingLimits` |
| renditions | twice the hard limit of the kind (`ImagePreset.HardLimit`), and the header | `ProcessingLimits.MaxRenditionBytes` |
| pixels, by the header alone | 64 million for JPEG and WebP (the whole frame of a 50-megapixel phone camera, 8192 × 6144), 25 million for the others and for a progressive JPEG, a lossless or animated WebP, which are decoded whole | `ImageEncoder`, `ShrinkOnLoad` |
| time | 20 s an image, 40 s a conversion; 30 s and 15 s of waiting for a turn | `ImageEncoder`, `Conversion:TimeoutSeconds`, `DocumentConverter` |
| at once | 2 images and 1 profile photo, 16 waiting in each lane; 1 conversion, 2 waiting | `WorkLane`, the settings below |
| a table | 5 MB, 10 001 rows, 100 columns; one at a time, `Workbooks:Waiting` more, 15 s for a turn; `TableBudget`: 8 000 000 characters, 400 000 cells, 1 000 000 shared texts, 20 s; unpacked 100 MB | `ProcessingLimits`, `TableReader`, `WorkbookGuard`, `WorkbookLane` |
| connections | 64, 32 requests each; headers of 8 KB; 10 s for the handshake and for the headers | `ProcessingApplication` |

A recognition: a file of 25 MB, 1 MB of text, one scan at a time with `Recognition:Waiting` more (15 s for a turn),
`Recognition:TimeoutSeconds` for one request and 45 s for one run of a program, `Recognition:MaxPages` pages a request, a page
drawn with its long side at 3508 pixels. **A long scan is read in parts**: a request reads what its pages and its time allow
and names the page the next one begins with (the page under way when the time ended, so nothing is lost); whoever asks
decides how far to go (the cabinet: `Documents:Search:Recognition:MaxPages`, 300). Pages none of which could be read are
still an answer while others follow. `pdfinfo` counts the pages, `pdftoppm` draws them one by one in grey, Tesseract reads each; an
image goes through libvips first. Tesseract is called with `--psm 1` (it finds how the page lies) and `thresholding_method=2`
(ink is told from paper place by place: a page photographed askew in uneven light was read to a fifth without it; the
measurement and its scripts: `docs/reviews/2027-01-02-scan-recognition-accuracy.md`, `tools/ScanAccuracy`). Each program runs
with a bare environment, on one thread, held by `prlimit`.

`ConverterProcess` gives LibreOffice only what begins like an archive, names the one format to read it as
(`--infilter`), a bare environment, a profile and a folder of the run, and ends it with its children when its time is
over.

## Mutual TLS

HTTP/2 over TLS 1.2 or 1.3. A client is let in when its certificate was issued by `Tls:ClientAuthorityPath` itself (no
intermediate authority), is in force, is for clients (extended key usage) and has exactly one common name, one of
`Tls:AllowedClients` (`PinnedAuthority`, `PemCertificates`). The system's authorities count for nothing and revocation
is not asked: a certificate is withdrawn by taking its name off the list or replacing the authority. The certificates
are read at the start: restart the service after replacing them (the cabinet reads its own anew within some ten
minutes).

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Tls:CertificatePath`, `Tls:KeyPath`, `Tls:ClientAuthorityPath` | empty | PEM files, all needed |
| `Tls:AllowedClients` | `odc-web`, `odc-worker` (`appsettings.json`) | common names; a setting replaces them by position (naming one twice allows it alone). The stack names both: the web process sends images and .docx files, the worker scans and tables |
| `Images:Concurrent`, `ConcurrentProfilePhotos`, `Waiting` | 2, 1, 16 | the two lanes |
| `Conversion:Command` | empty (the image: `/usr/bin/soffice`) | without it conversions fail and images work |
| `Conversion:WorkFolder` | `work` (the image: `/work`) | the service makes `odc-processing` in it and empties that at every start |
| `Conversion:TimeoutSeconds`, `Waiting` | 40 (5–600), 2 | |
| `Workbooks:Waiting` | 4 (0–64) | tables waiting; one is read at a time |
| `Workbooks:AllowedClients` | empty | who may send tables, of the names of `Tls:AllowedClients`; empty admits all of them. Only the worker needs to |
| `Recognition:Command`, `RasterizerCommand`, `PageCountCommand` | empty (the image: Tesseract, `pdftoppm`, `pdfinfo`) | all three needed; without them a recognition answers 503 and the rest works |
| `Recognition:LimiterCommand`, `DataFolder` | empty (the image: `prlimit`, the folder of the trained data) | |
| `Recognition:Languages` | `ukr+eng` | as Tesseract names them |
| `Recognition:WorkFolder` | `work` (the image: `/work`) | as the conversion's |
| `Recognition:TimeoutSeconds`, `MaxPages`, `Waiting`, `MemoryMegabytes` | 120 (10–600), 50 (1–500), 2 (0–64), 768 (128–8192) | of one request, which reads a part of a long scan; the cabinet's own time for a request (180) must be longer |
| `Logs:FilePath`, `RetainedFiles`, `MaxFileMegabytes` | empty (the image: `/var/log/odc/processing-.log`), 14, 50 | CLEF with `Service=processing`; the console always |

A setting it refuses ends the start with exit code 2.

## The container

`Dockerfile` (its first lines name the mounts) runs as 1654:1654 with a read-only root; it needs a tmpfs at `/work` and
`/tmp` and an `init`, since LibreOffice leaves children behind. Its health check only asks whether the port is open:
every request needs a client's certificate, and the container holds none. `ProcessingImageTests` and `StackSamplesTests`
of the cabinet hold both to it.

**What remains**: LibreOffice, Poppler and Tesseract run under the service's own account, so a document that takes it over can read the TLS
key and the other files under way, and answer in the service's name until the certificate is replaced. It reaches no
data of the cabinet, which checks every answer.
