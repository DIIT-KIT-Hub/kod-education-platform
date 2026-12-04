# Third-party notices

The MIT license in `LICENSE` covers the code of this repository written for ODC. It does **not** cover the
components below, which keep their own terms. Whoever distributes or deploys ODC must comply with them.

## Vendored without an open-source license

| Component | Where | Terms |
| --- | --- | --- |
| IIT EUSignCP-JS (the browser signing library and its trust list data) | `src/ODC.Web/wwwroot/lib/eusign` | Proprietary, © IIT (АТ «ІІТ»). Used under the vendor's permission; it may not be modified or relicensed. |
| IIT EUSignCP-CS native modules («ІІТ Користувач ЦСК») | `src/ODC.Web/Native/iit` | Proprietary, © IIT (АТ «ІІТ»). Used under the vendor's permission; see `Native/iit/README.md` for the release and hash. |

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
