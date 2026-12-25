# SCIM 2.0: provisioning of accounts

An organization's identity system (Entra ID, Okta, or another speaking RFC 7643/7644) creates, changes and blocks the
accounts of its people. Module Integrations, feature `Scim` (`Connections`: who may; `Protocol`: the messages); the accounts
are kept by module People through `IAccountProvisioning` (`PublicApi/AccountProvisioning`, rules in
`Provisioning/Services/ProvisioningRules`). No permission, package or outgoing request was added.

## The connection

- Made on `/integrations` (the tab «Облікові записи (SCIM)») by a holder of `users.manage`, with the step-up, for one
  organization; it names a **unit** the maker administers and a **role** they may hand out. A role with a platform-wide
  permission, `users.manage`, `users.import` or `users.security`, and the administrator's role, are refused
  (`provisioning_target`), also when the role grows later: the connection then changes nobody.
- The token `odc_scim_<id>_<secret>` (256 bits) is shown once; the database keeps its SHA-256. A renewal (step-up) replaces it
  at once, a revocation is final. The maker is told by e-mail, without the secret. At most 5 in force per organization.
- `ScimAuthenticationHandler` is a scheme of its own, chosen by the endpoint (`[Scim]`) or the token's prefix. The token opens
  `/api/v1/scim/v2` alone; cookies and API keys do not open it. Every refused token is one 401. The address of another
  organization is 404. Requests carry no antiforgery token and have no user.
- A restore of the platform ends every token (`ScimCopies`); the connections stay and are renewed by hand.

## What it may touch

- It sees only accounts it keeps (`provisioned_accounts`), everybody else is 404.
- `POST` creates an account without a password (the usual invitation goes out). A taken address or `externalId` is 409
  `uniqueness`, whoever has it. The only existing account it takes over is one carrying a mark of **this** organization that
  no connection in force keeps (removed, or of a revoked connection). Any other existing account, also one without a position,
  is refused: an administrator adds it.
- Refused addresses of accounts outside the organization are counted per connection (`RateLimits:ForeignAddresses`, a day),
  then 429 for a free and a taken address alike; audited in the platform's trail as `users.addresses-refused`, without the
  address.
- Changed: name, e-mail (the former address is told, the new one is unproven), phone, `externalId`, `active` (blocking ends the
  sessions). Never: password, authenticator, taxpayer number, permissions, other positions.
- 403 `account_protected` for an account that works in another organization or holds more here than the connection's role.
- `DELETE` blocks the account and takes the connection's position; documents and signatures stay.
- The user card shows the connection (`UserDetailsDto.provisionedBy`).

## The protocol

Base address: `{Email:SiteUrl}/o/{CODE}/api/v1/scim/v2` (without `/o/{CODE}` the token's organization is taken).

| Request | Answer |
|---|---|
| `GET /ServiceProviderConfig`, `/ResourceTypes[/User]`, `/Schemas[/{urn}]` | discovery; the token is needed here too |
| `GET /Users?filter=&startIndex=&count=` | `userName eq`, `externalId eq`, `emails.value eq`; 100 by default, at most 200 |
| `POST /Users` | 201 with `Location` and `ETag` |
| `GET /Users/{id}` | 304 for `If-None-Match` |
| `PUT`, `PATCH /Users/{id}` | 200; 412 for a stale `If-Match`; at most 100 operations |
| `DELETE /Users/{id}` | 204 |

- Groups, bulk, sort and change password are declared unsupported. ETags are declared supported, since they work.
- `PUT` without `active` or `externalId` keeps them; a missing patronymic or phone is cleared.
- `userName` decides over `emails`. Extensions and attributes the cabinet does not keep (`displayName`, `title`, `password`, …)
  are ignored.
- **Exception to RFC 9457**: these addresses answer SCIM errors (`application/scim+json`; `scimType`: `invalidSyntax`,
  `invalidValue`, `invalidPath`, `invalidFilter`, `noTarget`, `mutability`, `uniqueness`). Still problem details: an unhandled
  exception (503 `database_busy`), the 429 of the general limits, a value with U+0000, a wrong organization code in the
  address before the token is read.
- Body: 256 KB (413), JSON only (415).

## Entra ID

1. In the cabinet: Інтеграції → Облікові записи (SCIM) → Створити з'єднання; copy the address and the token.
2. Entra admin center → Enterprise applications → New application → Create your own → *Integrate any other application*.
3. Provisioning → Automatic. Tenant URL: the address; Secret Token: the token. Test Connection.
4. Mappings: switch off *Provision Microsoft Entra ID Groups*. For users keep:

| Entra attribute | SCIM attribute |
|---|---|
| `mail` | `userName` (matching attribute) |
| `Switch([IsSoftDeleted], , "False", "True", "True", "False")` | `active` |
| `surname` | `name.familyName` |
| `givenName` | `name.givenName` |
| `telephoneNumber` | `phoneNumbers[type eq "work"].value` |
| `objectId` | `externalId` |

5. **Remove the mapping of `emails[type eq "work"].value`**: with `userPrincipalName` in `userName` and another address there
   the two would replace each other at every cycle.
6. Assign the people, try *Provision on demand*, then start.

## Okta

1. Applications → Create App Integration → SWA or SAML; General → Provisioning: SCIM.
2. SCIM connector base URL: the address; unique identifier field: `userName`; actions: *Push New Users*, *Push Profile Updates*
   (not groups); authentication mode: HTTP Header with the token.
3. To App: Create Users, Update User Attributes, Deactivate Users. **Leave Sync Password off** (it would be ignored).
4. Application username format: *Email*. Mapping: `user.email` → `userName`, `user.lastName` → `familyName`,
   `user.firstName` → `givenName`, `user.primaryPhone` → `primaryPhone`.
5. Assign the people.

The names of the menus are those of the vendors at the time of writing; neither system was tried against the cabinet yet.

## Settings (`docs/CONFIGURATION.md`)

| Key | Default | Meaning |
|---|---|---|
| `Integrations:Scim:LongestLifetimeDays` | 365 | the longest life of a token (1–730) |
| `Integrations:Scim:DefaultLifetimeDays` | 180 | the life offered, and that of a renewal from the page |
| `Integrations:Scim:MaxPerOrganization` | 5 | connections in force (1–50) |
| `Integrations:Scim:RequestsPerMinute` | 300 | per connection, all servers together |
| `Integrations:Scim:FailuresPerMinute` | 30 | refused tokens per client address, all servers together |

## Management API

`/api/v1/integrations/scim-connections` (`users.manage`): `GET`, `GET /options`, `POST`, `POST /{id}/token`, `DELETE /{id}`.
Codes: `provisioning_target`, `scim_token_lifetime`, `scim_connection_limit`.

## Audit

`integrations.scim-connection-created`, `-renewed`, `-revoked`; `integrations.scim-user-created`, `-updated`, `-blocked`,
`-unblocked`, `-removed`, in the organization's trail; the user agent begins with `odc-scim/<connection id>`. A repeated message that
changes nothing writes nothing.

## Schema: a migration of the master is needed

- `scim_connections`: organization (FK, cascade), name (64), unit and role identifiers (no FK), creator (FK, set null),
  `token_hash` (check: 32 bytes), created, expires, last used, ended; indexes `(organization_id, created_at)`, `created_by_id`.
- `provisioned_accounts`: user (FK, cascade, unique), organization (FK, cascade), connection (no FK) with its name (64), unit and
  role identifiers, `external_id` (256; unique with the connection), created, updated, removed.
- Nothing in the organizations' databases. The application role needs DML on both tables (the usual grant of the model).

## For the threat model

- **A stolen token gives an account with the connection's role**: whoever holds it creates a person at a mailbox of theirs (or points
  a not yet activated account at it) and activates it as the owner would. Choose the narrowest role, a short life, and watch
  `integrations.scim-user-created`. It also renames and blocks the people of that connection.
- It reads no documents by itself and reaches no administrator and nobody else's account. A changed address gives no activated
  account away: the password and the authenticator stay.
- The attacker may learn that an address is used in the cabinet, within the daily limit, as an administrator may.
