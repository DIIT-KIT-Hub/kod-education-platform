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
- **Source.** Both are the vendor's public downloads, used unchanged: the native modules from
  `https://iit.com.ua/download/EUSignCP-CS-20260824.zip` (release and SHA-256 of the archive in
  `src/ODC.Web/Native/iit/README.md`), the browser library and its trust list data from the vendor's EUSignCP-JS
  package. `src/ODC.Web/Native/iit/manifest.json` pins the SHA-256 of every file the cabinet ships; the server refuses
  native modules that differ and reports a browser library that differs (`docs/SIGNING.md`).
- **Terms.** The EUSignCP-CS archive carries no license file — only the vendor's documentation (`.doc`) — and the
  browser library's files carry no license header. The project uses the
  library with the vendor's permission (the owner's arrangement with IIT); its written terms are **not** in this
  repository. Until they are, nobody should assume a right to redistribute, modify or sublicense the library beyond
  deploying the cabinet as the owner agreed with IIT.
- **Missing (for the owner):** the vendor's license or written permission (who may deploy and redistribute the
  library, in which products, and any notice IIT requires to be shown). Put its text or a reference to it here.

## Packages restored at build time

They are not stored in the repository but ship in a published build. The exact license text is in each package; list
them with `dotnet list package --include-transitive` and `pnpm licenses list` (in `src/ODC.Client`).

### Server (NuGet)

| Package | License |
| --- | --- |
| Microsoft ASP.NET Core, Entity Framework Core, Identity, OpenAPI, IdentityModel | MIT |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL | PostgreSQL License |
| EFCore.NamingConventions | Apache-2.0 |
| NetVips | MIT |
| NetVips.Native (libvips and the libraries it bundles) | LGPL-2.1-or-later (libvips) and the licenses of the bundled libraries |
| ClosedXML | MIT |
| CsvHelper | MS-PL or Apache-2.0 |
| HtmlSanitizer | MIT |
| MailKit, MimeKit | MIT |
| Markdig | BSD-2-Clause |
| QRCoder | MIT |
| Scalar.AspNetCore | MIT |
| Serilog, Serilog.AspNetCore | Apache-2.0 |
| Serilog.Sinks.Postgresql.Alternative | MIT |

### Client (npm)

| Package | License |
| --- | --- |
| React, React DOM, React Router | MIT |
| Tiptap (`@tiptap/*`), ProseMirror | MIT |
| Lingui (`@lingui/*`) | MIT |
| TanStack Query | MIT |
| `@microsoft/signalr` | MIT |
| openapi-fetch | MIT |
| react-hook-form, `@hookform/resolvers` | MIT |
| zod | MIT |
| lucide-react | ISC |

## Fonts

| Component | Where | License |
| --- | --- | --- |
| Manrope | `src/ODC.Client/src/shared/styles/fonts` | SIL Open Font License 1.1 (`OFL.txt` next to the font) |
