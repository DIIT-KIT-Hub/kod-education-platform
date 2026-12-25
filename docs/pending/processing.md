# The processing service (package `processing`)

Images are encoded by libvips and .docx files converted by LibreOffice: large native parsers fed with other people's
files. With `Processing:Url` set both run in a separate process, `services/processing`, which has no database, no key of the
cabinet, no secret but its own TLS key and no way out. Without it nothing changes (below).

## Who does what

| Step | Where |
| --- | --- |
| size, file type, signature, reserved space, malware scan (`UploadScan`) | the cabinet, before anything is sent |
| fairness between people (`FairImageProcessor`), the lane of conversions (`ConversionLane`) | the cabinet |
| decoding, crop, encoding; LibreOffice | the service |
| the check of the answer | the cabinet |

**The answer is trusted by nobody.** A PDF passes the same strict reader as one made on the server (`ConvertedPdf`).
Renditions pass `RenditionCheck`: a reader of AVIF's boxes that accepts only the form our encoder writes (`ftyp`, `meta`,
`mdat`, nothing before, between or after them; still pictures `av01`; the data covered exactly by the items; one size, the
one told; at most the budget of the kind).

*Decision:* the cabinet does not decode an answer with libvips. That would bring the very library back into the process
that was meant to be rid of it. What stays unproven is that the AV1 data inside is well formed; a browser decodes it in its
sandbox, as it does any image, and the files are served with their own type and `nosniff`.

## Protocol (HTTP/2, `src/ODC.Processing.Core/Protocol`)

| Request | Headers | Answer |
| --- | --- | --- |
| `POST /v1/images`, the file as the body | `ODC-Image-Kind: avatar\|news\|chat`; optionally `ODC-Image-Area: left,top,width,height`, fractions | 200 `application/vnd.odc.renditions`: `ODCR`, then version (1), width, height, length of the main file, length of the thumbnail (32 bits each, big-endian), then both files |
| `POST /v1/conversions/docx-to-pdf`, the file as the body | — | 200 `application/pdf` |
| `GET /health/live` | — | 200 |

Every request may carry `ODC-Trace-Id` (32 lower-case hexadecimal digits); anything else there is ignored. An answer without
a result has no body and names the reason in `ODC-Outcome`:

| Status | `ODC-Outcome` | The person sees |
| --- | --- | --- |
| 422 | `not-an-image` | what an unreadable image gives today |
| 422 | `too-complex` | 400 `image_too_complex` |
| 422 | `failed` | the converter's failure, as today |
| 503 with `Retry-After` | `busy` | 503 `image_busy` or `conversion_busy` |
| 400, 411, 413, anything else, no answer, a refused rendition | — | 503 `processing_unavailable` with `Retry-After` (new code) |

## Limits

| Limit | Value |
| --- | --- |
| an image, a document, a PDF | 25 MB each; `Content-Length` is required and nothing is read without a turn |
| renditions | twice (main and thumbnail) the hard limit of the kind, and the header |
| pixels | 50 million for JPEG and WebP, 25 million for the others, by the header alone |
| time | 20 s an image, 40 s a conversion, 30 s and 15 s of waiting for a turn, 60 s the whole exchange |
| at once | 2 images and 1 profile photo, 16 waiting in each lane; 1 conversion, 2 waiting |
| connections | 64, 32 requests each |

## Mutual TLS

The service listens on 8443 alone, TLS 1.2 or 1.3. A client is let in when its certificate was issued by
`Tls:ClientAuthorityPath`, is in force, is for clients (extended key usage) and has exactly one common name, one of
`Tls:AllowedClients`. The authorities of the system count for nothing, nothing is downloaded, revocation is not asked: a
certificate is withdrawn by taking its name off the list or replacing the authority. The cabinet pins the authority the same
way, checks the server's name against `Processing:Url`, and follows no redirect or proxy. An intermediate authority is
not supported: the authority signs the certificates itself.

The service reads its certificates at the start: restart it after replacing them. The cabinet reads its own anew within some
ten minutes.

## Settings of the cabinet (for `docs/CONFIGURATION.md`)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Processing:Url` | empty | `https://processing:8443`; empty: in this process, as before |
| `Processing:ClientCertificatePath`, `ClientCertificateKeyPath` | empty | PEM files; needed with an address |
| `Processing:CertificateAuthorityPath` | empty | PEM file of the authority that issued the service's certificate; needed with an address |
| `Processing:TimeoutSeconds` | 60 | 5–600, the whole exchange |

An address that is not https, or a file that is missing or unreadable, stops the start. `/health/ready` is degraded while
the service does not answer. With an address `Documents:Conversion:Command` is not used, and `Storage:Images` sets only the
fairness in front.

## Settings of the service

| Setting | Default | Meaning |
| --- | --- | --- |
| `Tls:CertificatePath`, `Tls:KeyPath`, `Tls:ClientAuthorityPath` | empty | PEM files, all needed |
| `Tls:AllowedClients` | `odc-web`, `odc-worker` | common names. A setting replaces the names by position: to allow one alone, set `Tls__AllowedClients__1` to the same name |
| `Images:Concurrent`, `ConcurrentProfilePhotos`, `Waiting` | 2, 1, 16 | the two lanes |
| `Conversion:Command` | empty (the image: `/usr/bin/soffice`) | without it conversions fail, images work |
| `Conversion:WorkFolder` | `work` (the image: `/work`) | the service makes `odc-processing` in it and empties that at every start |
| `Conversion:TimeoutSeconds`, `Waiting` | 40, 2 | |
| `Logs:FilePath`, `RetainedFiles`, `MaxFileMegabytes` | empty (the image: `/var/log/odc/processing-.log`), 14, 50 | CLEF with `@m` and `@mt`, `Service=processing`; the console always |

A start its settings do not allow ends with exit code 2.

## The container

- Image `services/processing/Dockerfile`, built from the root of the repository, linux/amd64. Packages:
  `libreoffice-writer-nogui` (MPL 2.0), `fonts-dejavu-core` (Bitstream Vera licence), `fonts-liberation` and
  `fonts-crosextra-carlito` (SIL OFL 1.1), `fonts-crosextra-caladea` (Apache 2.0). libvips comes from `NetVips.Native`.
- Account 1654:1654; `read_only: true`, `cap_drop: [ALL]`, `no-new-privileges:true`, `init: true` (LibreOffice starts
  children, which somebody has to reap), only the internal network `proc`, no published port.
- tmpfs `/work` (256 MB, `uid=1654,gid=1654,mode=0700`) and `/tmp` (16 MB, `mode=1777`: LibreOffice keeps its pipes there and
  has no setting for it), both `nosuid,nodev`. Whether `noexec` suits LibreOffice has to be tried.
- Memory: 512 MB is the least and an estimate. An image of 25 million pixels takes some 100 MB decoded, LibreOffice 200–300 MB, the
  tmpfs counts too. On such a machine set `Images__Concurrent=1`; with 1 GB the defaults fit. `cpus: 2`.
- The health check of the image only asks whether the port is open, since every request needs a certificate.

## A deployment in one process

It stays as it is: `Processing:Url` is empty by default, the encoding and the launch of LibreOffice moved into the library
`ODC.Processing.Core` unchanged, and the settings, the limits, the codes and the log lines are the former ones. No client,
certificate or readiness check is created.

## The next kind of work

Texts for the search and OCR (`POST /v1/texts`) are not built. What they need is there: `WorkLane`, `Refusals.HasLength`, the
gate and the log on the service's side, `ProcessingClient.SendAsync(route, content, length, maxAnswer, headers)` on the
cabinet's. New are a route with limits in `Protocol/`, an endpoint and the check of the answer.

## For the build server (nothing of it was changed)

- Restore, build and test `services/processing/ODC.Processing.slnx`; its `packages.lock.json` files have to be made first.
- CodeQL, the daily list of vulnerable packages and Dependabot (`/services/processing`) should see the second solution.
- CODEOWNERS: `services/processing/`, `src/ODC.Processing.Core/` and `src/ODC.Platform/Infrastructure/Processing/`.
- `docs/threat-model.md`: the new boundary between the cabinet and the service.

## What a penetration test should try

1. Reach the service from every other container and from outside; without a certificate, with another authority's, with that
   of `valkey` or `rabbitmq`, with an expired one, with the service's own.
2. Plain HTTP, HTTP/1.1, TLS 1.1, many half-open handshakes, bodies sent a byte at a time, resets of streams in a loop.
3. Bombs: huge headers of images, animations of thousands of frames, nested archives and external links in a .docx (the
   network must give nothing), macros, documents that take minutes.
4. A replaced service: answer the cabinet with HTML, SVG, an AVIF with trailing data, endless bodies, redirects.
5. From a shell in the container: is there anything but the TLS key; can anything outside `/work`, `/tmp` and the log be written;
   does one conversion see another's files.
6. Stop the service in the middle of uploads: 503, no file kept, no reserved space left behind.

**What remains.** LibreOffice runs under the account of the service, so a document that takes LibreOffice over can read the
service's TLS key and other files under way, and impersonate the service until the certificate is replaced. It gains no
data of the cabinet and no way into it: the key is for servers, no client of the stack accepts it as a client's, and the cabinet
checks every answer.
