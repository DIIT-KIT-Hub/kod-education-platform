# Ready-made packs of document types

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, the `CLAUDE.md` of the document tests,
`docs/API.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

Two packs, `hr` (13 types) and `education` (14 types), defined in code (`Packs/Domain` of the module Documents). Installing one
creates ordinary types with their fields and numbers and, where it can, one base route. The organization owns them from then on.

| Address (`documents.types`) | What it does |
| --- | --- |
| `GET /api/v1/document-packs` | the packs with their latest installation here |
| `GET /api/v1/document-packs/{id}` | the preview: each type and the route with its state |
| `POST /api/v1/document-packs/{id}/installation` | body `codes`, `includeRoute`; creates the choice in one save |

- Error codes: `document_type_limit` (400, the existing one), `document_pack_changed` (409: a type or a route changed meanwhile).
- Rate limit: the existing policy of the changes of document types. No new setting, no new permission.
- Audit: `documents.pack-installed` in the organization's trail, one entry for the whole installation.
- Client: `/admin/document-types/packs`, reached from the page of the types; help topic `admin-document-packs`.

## Migration (organizations' databases only)

A new table `installed_document_packs`; the master does not change.

| Column | Type |
| --- | --- |
| `id` | `uuid`, primary key |
| `pack_id` | `varchar(32)`, not null |
| `pack_version` | `integer`, not null, check `ck_installed_document_packs_version` (`> 0`) |
| `types` | `jsonb`, not null, check `ck_installed_document_packs_types` (an array): the code and identifier of every created type |
| `route_id` | `uuid`, null, with a comment |
| `installed_by_id` | `uuid`, not null, foreign key to `members`, `ON DELETE RESTRICT` |
| `installed_at` | `timestamptz`, not null |

Indexes: `(pack_id, installed_at)` and the one EF Core adds for `installed_by_id`. The identifiers of types and of the route are
no foreign keys on purpose: the organization may delete both, and the row still says what was created.

## Rules

- **The preview and the installation use one plan** (`DocumentPackPlanner`). A type is compared by its code, then its name, then
  the template of its numbers. What exists is never changed, and a colliding type is left out and named, never renamed.
- **A deleted type is offered, not forced**: `Removed` means an earlier installation created that code and it is gone. The page
  leaves it unticked; the server creates only the codes the request names.
- **One row per installation that created something.** An installation with nothing to create writes neither a row nor an entry.
- **The route is addressed to positions** (`hr`: HR specialist approves, head signs; `education`: deputy head approves, head
  signs). It is created only when each position is held in the root unit, or in exactly one unit of the organization itself, and
  the person also holds `documents.routes`. Nested organizations are not searched. Otherwise the preview says why.
- **Stored in Ukrainian, shown translated**: `Texts.In("document-pack", …)` with a variable, so `LocalizationTests` does not see
  these texts; `DocumentPackDefinitionTests` checks that each has a translation.
- **The school years** of the education pack are those around the day of the installation (a year begins on 1 September). The
  organization adds later years to the field itself.
- A change of a pack raises its `Version`. Installed types are not updated.
- The packs are starting points. No text may call them state or approved forms.

## Threat model

The packs come from the code, not from a file or the network. An installation needs `documents.types`, writes only into the
database of the request's organization and gives nobody access to anything.

## Left out

- No `.docx` templates in the packs.
- No uninstall: the page says so, and a type is deleted or made inactive like any other.

## Expected of the generated API types

`DocumentPackDto`, `DocumentPackInstallationInfoDto`, `DocumentPackPreviewDto`, `DocumentPackTypeDto`, `DocumentPackRouteDto`,
`DocumentPackItemState`, `InstallDocumentPackRequestDto`, `DocumentPackInstallationDto`, `CreatedPackTypeDto`.
