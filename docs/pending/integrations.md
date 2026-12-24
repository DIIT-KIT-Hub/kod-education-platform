# Integrations: notes to merge

For developers and operators; what the existing guides should say about the module `ODC.Modules.Integrations` once this
package is merged. The guide for the authors of integrations is `docs/INTEGRATIONS.md`.

## To do at the merge

1. Restore without locked mode and commit the lock files: new ones for `src/Modules/ODC.Modules.Integrations`,
   `src/Modules/ODC.Modules.Integrations.Contracts` and `tests/Modules/ODC.Modules.Integrations.UnitTests`; changed ones for
   `src/ODC.Web`, `tests/ODC.Testing` and every other test project (they list the modules).
2. Migrations: master `api_keys`; organizations `webhook_subscriptions`, `webhook_deliveries`. Then
   `ODC_UPDATE_MIGRATION_LIST=1` for `MigrationListTests` and `MigrationOperationsTests`.
3. `ODC_UPDATE_DOCS=1` for `ApiReferenceTests` (`docs/API.md`).
4. Move `src/ODC.Client/src/locales/pending/integrations.json` into the catalogs (`pnpm i18n:extract`), regenerate
   `schema.d.ts` from a running server and compare it with the hand-written part.
5. `docs/CONFIGURATION.md`: the table at the end of `docs/INTEGRATIONS.md`. `docs/ARCHITECTURE.md` and the root `CLAUDE.md`:
   seven modules. `docs/threat-model.md`: the two entry points below. `README.md`: a link to `docs/INTEGRATIONS.md`.

## API keys

- A key is a row of the master's `api_keys`: a person, an organization, scopes, an end, the SHA-256 of a 256-bit secret and
  the fingerprint of the account's security stamp. Any new stamp (a password changed or reset, a block, all sessions ended)
  therefore stops it without a write; a check at every request compares them.
- `JwtAuthenticationHandler` forwards a request with `Authorization: Bearer odc_pat_…` to the scheme `ApiKey`
  (`ApiKeyAuthenticationHandler`); cookies are neither read nor renewed. `ApiKeySurface` is an allow-list of endpoints: a new
  endpoint is closed to keys until it is added there and to `docs/INTEGRATIONS.md`.
- `OrganizationMiddleware` and `OrganizationScopes` narrow the owner's permissions by `ApiKeyDefaults.Narrow`: the key's
  organization only, its scopes only, nothing when the owner lost `integrations.use`. The owner must be a member there.
- `AntiforgeryEndpointFilter` lets a request pass without the token only when its identity is of the scheme `ApiKey`. Such a
  request has no sign-in, so `[RequiresStepUp]` always refuses it.
- Audit: the entry's user agent begins with `odc-api-key/<id> "<name>"`. A column of its own would stand outside
  `AuditChain.LinkHash`, or change the hash of every existing entry; the user agent is covered already. A client that sends
  this text itself is written as `(unverified) …`.
- `platform restore` ends every key (`ICredentialCopies`): a key revoked after the backup must not work again. Ended keys go
  after 90 days, those of erased accounts within the hour.

## Webhooks

- One internal event feeds them all: `documents.signing-progressed` (`DocumentSigningProgressed`), read by
  `DocumentWebhooks` through the outbox. `DocumentEvents.Of` alone turns it into the public names:

  | Public event | When the internal event is delivered |
  | --- | --- |
  | `document.submitted` | the author acted and the document was sent in the same request |
  | `document.signed` | somebody else acted and nothing below says otherwise |
  | `document.completed` | the document is signed by everyone, completed by this change |
  | `document.refused` | the document is rejected, completed by this change |
  | `document.withdrawn` | the author acted and the document is not sent |

  `document.deleted` is left out: the internal `ItemDeleted` does not tell a document from a chat.
- `WebhookDeliveryService` visits the organizations `WebhookSchedule` expects due rows in; `WebhookSender` claims 20 rows for
  5 minutes (`FOR UPDATE SKIP LOCKED` in a materialized query, under an advisory lock) and sends 5 at once, outside any
  transaction. A server that dies in between sends them again: at least once.
- Requests go only to public addresses, checked after the name is resolved, over TLS, with no proxy and no redirect; nothing
  of the answer is kept but its status. The address is masked in the audit trail, whose details name the host.
- The secret (256 bits) is encrypted with Data Protection. When it cannot be read, a delivery fails with `SecretUnreadable`
  until the secret is replaced.

## For the operator

- Metric `odc.webhook.deliveries` (`delivered`, `retried`, `dead`). Log lines name the host, never the address.
- Audit: `integrations.api-key-created`, `-revoked`, `-expired`; `integrations.webhook-created`, `-updated`, `-deleted`,
  `-secret-rotated`, `-redelivered`, `-tested`, `-disabled`.
- Outgoing HTTPS to the allowed ports must be open; `Integrations:Webhooks:AllowedPorts` changes them.
- A leaked key: revoke it («Ключі працівників»), or end the owner's sessions, which stops all of their keys at once.
