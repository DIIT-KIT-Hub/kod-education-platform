# CLAUDE.md — services/processing (the processing service)

A process of its own that parses other people's files for the cabinet: images become AVIF (libvips), .docx files PDFs
(LibreOffice). A bug in either library then meets a process without a database, keys of the cabinet or a way out. It has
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

- **Of the cabinet it references `src/ODC.Processing.Core` alone** (`ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_library`).
  The leaf library holds the encoding, the launch of the converter, the lanes, the protocol and the pinned authority: a
  change of a limit or a header is made there once, for both sides.
- **One way in** (`Hosting/ProcessingApplication`): port 8443, HTTP/2, a client certificate of the configured authority with
  an allowed common name (`ClientGate`, asked in the handshake and again by `RequestGate`). `/health/live` is no exception.
  No setting or variable opens another listener. Without its certificates it does not start (exit 2).
- **A body is read only by whoever holds a turn**, after its length was checked (`Refusals.HasLength`). Another kind of work
  (texts, say) is a route and limits in the leaf library, an endpoint with a lane of its own here, a method over
  `ProcessingClient` in the cabinet — and a check of the answer there.
- **The cabinet trusts nothing this service answers**: never move a check of a result here in place of the cabinet's.
- The log holds who asked, the address, the length, the status and the time: never a file's name or content. A header
  reaches it only when it has the exact form of a trace.
- Files of a conversion lie in a folder of its run under `Conversion:WorkFolder`, deleted after it; the start empties the
  service's folder there.
- **No network, no secret but its TLS key**: it calls nobody, and its container has an internal network alone. A setting
  that names another server or holds a password does not belong here.
- Tests (`tests/ODC.Processing.Tests`) run the real service on a free port with certificates made in memory, and compare it
  with the library on `tests/fixtures/processing` (written by `generate.mjs` there). A script stands in for LibreOffice.

## Protocol (`src/ODC.Processing.Core/Protocol`)

| Request | Headers | Answer |
| --- | --- | --- |
| `POST /v1/images`, the file as the body | `ODC-Image-Kind: avatar\|news\|chat`; optionally `ODC-Image-Area: left,top,width,height`, fractions | 200 `application/vnd.odc.renditions` (`RenditionFrame`): `ODCR`, then version (1), width, height, length of the main file and of the thumbnail (32 bits each, big-endian), then both files |
| `POST /v1/conversions/docx-to-pdf`, the file as the body | — | 200 `application/pdf` |
| `GET /health/live` | — | 200 |

Every request may carry `ODC-Trace-Id` (32 lower-case hexadecimal digits); anything else there is ignored. An answer
without a result names the reason in `ODC-Outcome` (`ProcessingOutcomes`):

| Status | `ODC-Outcome` | What the cabinet makes of it |
| --- | --- | --- |
| 422 | `not-an-image` | an image that cannot be read |
| 422 | `too-complex` (pixels or time) | 400 `image_too_complex` |
| 422 | `failed` | 503 `conversion_failed` |
| 503 with `Retry-After` | `busy` | 503 `image_busy` or `conversion_busy` |
| 400 (headers), 403 (a stranger), 411 (no length), 413 (too long), anything else, no answer | — | 503 `processing_unavailable` |

A change of the protocol is deployed on both sides together: there is one version and no negotiation.

## Limits

| Limit | Value | Where |
| --- | --- | --- |
| an image, a document, a PDF | 25 MB each | `ProcessingLimits` |
| renditions | twice the hard limit of the kind (`ImagePreset.HardLimit`), and the header | `ProcessingLimits.MaxRenditionBytes` |
| pixels, by the header alone | 50 million for JPEG and WebP, 25 million for the others | `ImageEncoder` |
| time | 20 s an image, 40 s a conversion; 30 s and 15 s of waiting for a turn | `ImageEncoder`, `Conversion:TimeoutSeconds`, `DocumentConverter` |
| at once | 2 images and 1 profile photo, 16 waiting in each lane; 1 conversion, 2 waiting | `WorkLane`, the settings below |
| connections | 64, 32 requests each; headers of 8 KB; 10 s for the handshake and for the headers | `ProcessingApplication` |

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
| `Tls:AllowedClients` | `odc-web`, `odc-worker` (`appsettings.json`) | common names; a setting replaces them by position, so the stack names `odc-web` twice to allow it alone |
| `Images:Concurrent`, `ConcurrentProfilePhotos`, `Waiting` | 2, 1, 16 | the two lanes |
| `Conversion:Command` | empty (the image: `/usr/bin/soffice`) | without it conversions fail and images work |
| `Conversion:WorkFolder` | `work` (the image: `/work`) | the service makes `odc-processing` in it and empties that at every start |
| `Conversion:TimeoutSeconds`, `Waiting` | 40 (5–600), 2 | |
| `Logs:FilePath`, `RetainedFiles`, `MaxFileMegabytes` | empty (the image: `/var/log/odc/processing-.log`), 14, 50 | CLEF with `Service=processing`; the console always |

A setting it refuses ends the start with exit code 2.

## The container

`Dockerfile` (its first lines name the mounts) runs as 1654:1654 with a read-only root; it needs a tmpfs at `/work` and
`/tmp` and an `init`, since LibreOffice leaves children behind. Its health check only asks whether the port is open:
every request needs a client's certificate, and the container holds none. `ProcessingImageTests` and `StackSamplesTests`
of the cabinet hold both to it.

**What remains**: LibreOffice runs under the service's own account, so a document that takes it over can read the TLS
key and the other files under way, and answer in the service's name until the certificate is replaced. It reaches no
data of the cabinet, which checks every answer.
