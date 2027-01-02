# Third-party notices

The MIT license in `LICENSE` covers the code of this repository written for ODC. It does **not** cover the
components below, which keep their own terms. Whoever distributes or deploys ODC must comply with them.

## Vendored without an open-source license

| Component | Where | Terms |
| --- | --- | --- |
| IIT EUSignCP-JS (the browser signing library and its trust list data) | `src/ODC.Web/wwwroot/lib/eusign` | Proprietary, © IIT (АТ «ІІТ»). See [the IIT signing library](#the-iit-signing-library). |
| IIT EUSignCP-CS native modules («ІІТ Користувач ЦСК») | `src/ODC.Web/Native/iit` | Proprietary, © IIT (АТ «ІІТ»). See [the IIT signing library](#the-iit-signing-library). |

### The IIT signing library

What is known, and nothing more:

- **Owner.** The browser library (EUSignCP-JS) and the native modules (EUSignCP-CS) are software of АТ «ІІТ» (IIT),
  the vendor of «ІІТ Користувач ЦСК». They are not open source and are not
  covered by `LICENSE`.
- **Source.** The native modules are unchanged files (all but the drivers of hardware keys) of the vendor's public archive
  `https://iit.com.ua/download/EUSignCP-CS-20260824.zip` (release and SHA-256 of the archive in
  `src/ODC.Web/Native/iit/README.md`). The browser files do not come from the vendor itself (IIT publishes no JavaScript
  distribution; its integrator copy is given on request) but from the public ID.GOV.UA sign widget v20260209: the
  scripts `euscpt.js`, `euscpm.js` and `euscp.ex.js` are cut unchanged from its worker (but for line endings). The trust list data is from
  `https://iit.com.ua/download/productfiles/`. `src/ODC.Web/Native/iit/provenance.json` records the widget's files and the
  archive with their SHA-256, and `tools/IitProvenance/verify.mjs` rebuilds the scripts and compares the native modules
  with them (reviews R7-V06, R7-Z02). `src/ODC.Web/Native/iit/manifest.json` pins the SHA-256 of every file the cabinet ships; the server refuses
  native modules that differ and reports a browser library that differs (`docs/SIGNING.md`).
- **Terms.** The EUSignCP-CS archive carries no license file — only the vendor's documentation (`.doc`) — and the
  browser library's files carry no license header. The owner reports an arrangement with IIT about this use, but no
  written permission or license is in this repository, so that permission is **not confirmed** here (review L45,
  sixth round: the notice must not claim what it cannot show). Until its text is recorded below, nobody should assume a right to
  redistribute, modify or sublicense the library, or to deploy it beyond the owner's own cabinet.
- **Hardware keys.** IIT licenses the use of hardware keys (tokens, smart cards, the network crypto module) for a fee.
  The cabinet has no such license yet, so it ships none of their files and signs with file keys; hardware keys are to come
  later, with the license (`src/ODC.Web/Native/iit/README.md`, "Hardware keys: later").
- **Missing (for the owner):** the vendor's license or written permission (who may deploy and redistribute the
  library, in which products, and any notice IIT requires to be shown). Put its text or a reference to it here.

## Packages restored at build time

They are not stored in the repository but ship in a published build. The exact license text is in each package; list
them with `dotnet list package --include-transitive` and `pnpm licenses list` (in `src/ODC.Client`).

### Server (NuGet)

| Package | License |
| --- | --- |
| Microsoft ASP.NET Core, Entity Framework Core, Identity, OpenAPI, IdentityModel | MIT |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Npgsql.OpenTelemetry | PostgreSQL License |
| EFCore.NamingConventions | Apache-2.0 |
| NetVips | MIT |
| NetVips.Native (libvips and the libraries it bundles) | LGPL-2.1-or-later (libvips); see "Native image libraries" below |
| ClosedXML | MIT |
| CsvHelper | MS-PL or Apache-2.0 |
| DnsClient | Apache-2.0 |
| AWSSDK.S3, AWSSDK.Core | Apache-2.0 |
| HtmlSanitizer | MIT |
| MailKit, MimeKit | MIT |
| Markdig | BSD-2-Clause |
| QRCoder | MIT |
| RabbitMQ.Client | Apache-2.0 or MPL-2.0 |
| StackExchange.Redis, Pipelines.Sockets.Unofficial (with `Microsoft.AspNetCore.SignalR.StackExchangeRedis`) | MIT |
| Scalar.AspNetCore | MIT |
| Serilog, Serilog.AspNetCore | Apache-2.0 |
| Serilog.Sinks.Postgresql.Alternative | MIT |
| Serilog.Sinks.OpenTelemetry | Apache-2.0 |
| OpenTelemetry (`OpenTelemetry.Extensions.Hosting`, `.Exporter.OpenTelemetryProtocol`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http`, `.Instrumentation.Runtime`) | Apache-2.0 |

### Client (npm)

| Package | License |
| --- | --- |
| React, React DOM, React Router | MIT |
| Tiptap (`@tiptap/*`), ProseMirror | MIT |
| Lingui (`@lingui/*`) | MIT |
| TanStack Query, TanStack Virtual (`@tanstack/react-virtual`) | MIT |
| `@microsoft/signalr` | MIT |
| openapi-fetch | MIT |
| react-hook-form, `@hookform/resolvers` | MIT |
| zod | MIT |
| lucide-react | ISC |
| pdf.js (`pdfjs-dist`) | Apache-2.0 |

pdf.js ships files of others, which the client build copies with their licenses into `assets/pdf/<version>/`: Adobe's
character maps (`cmaps/`, BSD-3-Clause), the image decoders OpenJPEG (BSD-2-Clause) and PDFium's JBIG2 (BSD-3-Clause) in
`wasm/`, and in `standard_fonts/` the Foxit fonts of PDFium (BSD-3-Clause) and Red Hat's **Liberation Sans** under the
**GNU GPL version 2 with Red Hat's font exceptions** (`LICENSE_LIBERATION`). Liberation Sans stands in for Helvetica and
Arial in a PDF that does not embed them. The four font files are unmodified, served beside the application and never built
into its code; whoever passes a published build on passes the fonts on too, so `LICENSE_LIBERATION` must stay with them.

## Native image libraries (NetVips.Native)

The image processing of ODC (`VipsImageProcessor`: every uploaded photo becomes AVIF) loads **libvips** through NetVips.
A published build contains the prebuilt shared library of the target platform (`libvips.so.42` on Linux,
`libvips-42.dll` on Windows, `libvips.42.dylib` on macOS) from the `NetVips.Native.<platform>` package
(github.com/kleisauke/libvips-packaging, built from the libvips source at github.com/libvips/libvips). It bundles the
libraries below, used under the terms listed; the package's own list is in its `THIRD-PARTY-NOTICES.md`.

| Library | Used under the terms of |
| --- | --- |
| aom | BSD-2-Clause and the Alliance for Open Media Patent License 1.0 |
| cairo | MPL-1.1 |
| cgif, expat, harfbuzz, lcms, libffi, libnsgif, libultrahdr, libxml2, pixman | MIT |
| fontconfig, freetype, libpng, libtiff | their own BSD-like licenses (fontconfig, FreeType, libpng, libtiff) |
| highway | BSD-3-Clause |
| libarchive, libimagequant | BSD-2-Clause |
| libwebp | BSD-3-Clause |
| mozjpeg | zlib, IJG and BSD-3-Clause |
| zlib-ng | zlib |
| **libvips** | **LGPL-2.1-or-later** |
| **fribidi, glib, libexif, libheif, librsvg, pango, proxy-libintl** | **LGPL-3.0-or-later** (the package states LGPLv3, "via the any later version clause of the LGPLv2 or LGPLv2.1") |

**The LGPL libraries are shared libraries, not part of ODC's own code.** ODC links to libvips dynamically (the library
is a separate file next to the application: `runtimes/<platform>/native/` of a published build), so the library can be
replaced by another build of libvips with the same interface (the `NetVips.Native` package version in
`Directory.Packages.props`, or a libvips of the operating system) without rebuilding ODC; ODC does not modify the
libraries. The texts of the licenses are in the `licenses` folder of the repository and of a published build:

- `licenses/LGPL-2.1.txt` — GNU Lesser General Public License, version 2.1 (the terms libvips is offered under; later
  versions may be chosen, which is how the libraries above that are LGPL-3.0 are used);
- `licenses/LGPL-3.0.txt` — GNU Lesser General Public License, version 3 (the libraries above that are LGPL-3.0);
- `licenses/GPL-3.0.txt` — GNU General Public License, version 3, which the LGPL-3.0 supplements;
- `licenses/MPL-1.1.txt` — Mozilla Public License, version 1.1 (cairo, the Ukrainian dictionary);
- the Alliance for Open Media Patent License 1.0 (aom): https://aomedia.org/license/patent-license/ .

The source of the shipped binaries is available from the projects above (libvips-packaging builds each release from
tagged sources); on request the operator of an ODC deployment passes the same references on to its users.

A published build also contains this file and `LICENSE` at its root (`ODC.Web.csproj`).

## The Ukrainian dictionary

| Component | Where | License |
| --- | --- | --- |
| Hunspell dictionary of Ukrainian (`uk_UA`) 6.8.6 of the project VESUM (`dict_uk`), https://github.com/brown-uk/dict_uk/releases/tag/v6.8.6 | `src/ODC.Platform/Infrastructure/Morphology/hunspell-uk_UA.zip`, the published archive unmodified, embedded in `ODC.Platform` (the forms of words in the search) | GPL-3.0-or-later, LGPL-2.1-or-later or MPL-1.1; used here under MPL-1.1 (`licenses/MPL-1.1.txt`) |

The archive holds the dictionary in its source form (`uk_UA.aff`, `uk_UA.dic`) with the notices of its authors. `supplement.txt`
beside it is the cabinet's own and no part of the dictionary.

## Fonts

| Component | Where | License |
| --- | --- | --- |
| Manrope | `src/ODC.Client/src/shared/styles/fonts` (the interface, WOFF2) and `src/ODC.Client/src/shared/signing/fonts` (the signature protocol PDF: Regular and Bold TTF, embedded as subsets; `ODC.Platform` embeds the same two files with their `OFL.txt` for the PDFs the server writes — the reports of the cabinet and the documents written in it —, and the letter of the mark on the reports is an outline taken from the bold one) | SIL Open Font License 1.1 (`OFL.txt` next to each copy) |
