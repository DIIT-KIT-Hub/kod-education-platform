# Sign-in through an organization's OpenID Connect provider

Notes for merging into `CLAUDE.md` (root, `src/Modules`, `src/ODC.Web`, `src/ODC.Client`, `tests/ODC.IntegrationTests`),
`docs/SECURITY.md`, `docs/DEPLOYMENT.md`, `docs/JWT-CONFORMANCE.md` and `docs/threat-model.md`. Nothing here was built or run
yet, and no real provider was asked.

**A provider replaces the password, never the cabinet's second factor.** Its answer opens the same pending sign-in a right
password opens; the authenticator (its enrolment for a new account) follows. Trusting a provider's own multi-factor sign-in
(`amr`, `acr`) is a possible later option, not built.

## What was added

The feature is `Auth/Sso/` of the module Identity; the links of an account are in `Profile/` (one's own) and in the module
People, `Users/` (the card).

| Address | What it does | Permission |
| --- | --- | --- |
| `GET /api/v1/auth/sso/providers` | the enabled providers (`id`, `name`) for the sign-in page | anonymous |
| `POST /api/v1/auth/sso/{id}/start` | begins a sign-in: `returnUrl`, `rememberMe` → `authorizationUrl` | anonymous |
| `GET /api/v1/auth/sso/callback` | the one redirect URI: `code`, `state`, `error`, `iss` → 302 to a page of the cabinet | anonymous |
| `GET`, `POST /api/v1/sign-in-providers`, `PUT`, `DELETE …/{id}` | the providers; the list carries `redirectUri` and `limit`, never a secret | `administration.all`; step-up for a change |
| `GET /api/v1/profile/sign-in-links`, `DELETE …/{provider}` | one's own links | the person; step-up to detach |
| `GET /api/v1/users/{id}/sign-in-links`, `DELETE …/{provider}` | the links on the card | `users.security`; step-up to detach |

Client: the buttons and the refusals on `/account/login`, the page `/admin/sign-in-providers`, «Вхід через» on the user card,
the card «Вхід через організацію» on the security page, the help topic `admin-sign-in-providers`.

## Rules

- **Protocol**: authorization code with PKCE (S256), `state`, `nonce`, `scope=openid email`. What a sign-in began with is in the
  cookie `__Host-Http-odc.sso` (Data Protection, 10 minutes) and counts once on every server (`TwoFactorRedemptions`).
  The cookie is `SameSite=Lax`, the only one of the cabinet: a `Strict` one does not come back with the provider's redirect.
  It opens nothing by itself, but it is an exception to the rule in `src/ODC.Web/CLAUDE.md` that every cookie is `Strict`.
- **The callback answers only with a redirect** to a page of the cabinet: `/account/login-2fa`, `/account/setup-authenticator`
  or `/account/login?sso=<code>`. Nothing of the provider's answer is reflected.
- **Outgoing requests** go through `PublicAddresses.ConnectAsync`: https, a public DNS name, ports 443 and 8443, no proxy,
  redirects or cookies, 10 s, 1 MiB; only hosts are logged. A provider on a private network is therefore not supported.
  The authorization, token and key addresses are those the issuer's own discovery document gives, all https; the document must
  name exactly the configured issuer. It is kept for 24 hours; an unknown `kid` reads the keys again at most once a minute.
- **Whose account**: the one linked with the token's `sub`; else the one that has the token's address, when `email_verified` is
  true, the domain is the provider's and the owner proved the address in the cabinet. It is linked then and the owner is told by
  e-mail. No account is ever created. One account has at most one `sub` per provider.
- **Refused**: a blocked account; a holder of `administration.all` in any organization, asked at every sign-in (when an
  organization does not answer, nobody is let in: `sso_unavailable`); an account whose address nobody proved.
- **An account that awaits activation** is activated by the first sign-in, in one save with the link: the address proved, the
  activation requests closed, a random password nobody knows set. An administrator's reset of the authenticator stays in force:
  the e-mailed code is still asked for.
- **Links** are rows of `user_logins` (provider's identifier, `sub`, the provider's name). They go when the provider is deleted,
  when its issuer or client identifier changes (the secret is asked for again), and for the people whose domain is taken from it.

### What to know (pitfalls)

- **Detaching is no block.** While the provider lets the person in, the next sign-in links the account again.
- Whoever was activated by a provider has no password they know: before detaching or deleting the provider an administrator
  resets their password. Changing one's own password needs the current one, so they cannot set one themselves.
- An administrator's password reset leaves the links: the next sign-in through the provider activates the account again.
- The identifier decides after the first sign-in: a person whose address changed at the provider still opens their account.
- The completed `auth.sign-in` entry does not name the provider; `auth.sso-linked` and the refusals do.
- The brief named `users.manage` for detaching on the card; the code uses `users.security`, like every other security action there.

## Settings

None new. The redirect URI is `Email:SiteUrl` + `/api/v1/auth/sso/callback`: a change of the public address must be made at every
provider too. The callback and `POST /auth/sso/…` count toward the existing `RateLimits:AnonymousAccount`, as the step `sso`.

## Error codes

`sign_in_provider_name_taken`, `sign_in_provider_domain_taken`, `sign_in_provider_limit` (409); `sign_in_provider_secret`,
`sign_in_provider_unreachable` (400); `sso_unavailable` (503, at the start). In the address of the sign-in page: `sso_failed`,
`sso_no_account`, `sso_unavailable`.

`sso_no_account` tells whoever proved an address to the provider that it has no account, as the brief decided; nobody learns it
of an address that is not theirs.

## Audit actions

`auth.sso-linked`, `auth.sso-unlinked`, `auth.sso-provider-created`, `auth.sso-provider-updated`, `auth.sso-provider-deleted`;
the existing `auth.account-activated`, `auth.sign-in-failed` and `auth.locked-out` name the provider in their details. The secret
shows only that it changed.

## Database (a migration of the master is needed)

- `identity_providers`: `id`, `name` (citext, unique), `issuer` (check: https), `client_identifier`, `secret` (Data Protection),
  `is_enabled`, the times, `xmin`.
- `identity_provider_domains`: `provider_id` (cascade), `domain` (unique over all providers).
- `user_logins`: no change. Nothing in the organizations' databases.

The application role needs its usual rights on both tables (`MasterAccessOf` gives them to every table of the model).

## Setting a provider up (for `docs/DEPLOYMENT.md`)

Register a confidential web application with the redirect URI the page shows, the flow "authorization code" and the scopes
`openid email`. The steps below are from general knowledge of the products and must be checked in their consoles.

- **Microsoft Entra ID**: issuer `https://login.microsoftonline.com/<tenant id>/v2.0` — the tenant's own, never `common` or
  `organizations`. **Entra does not send `email_verified` by default, so its sign-ins are refused** (`sso_failed`, the log says
  `email_verified`). Either the tenant adds a claim that arrives as the boolean `email_verified`, which must be tried, or the owner
  decides on another proof for Entra (the claim `xms_edov`); the code trusts nothing less now.
- **Google Workspace**: issuer `https://accounts.google.com`; the consent screen "Internal". The token's `hd` must name the
  address's domain; an address of `gmail.com` needs none.
- **Keycloak**: issuer `https://<host>/realms/<realm>`; client authentication on, standard flow only, PKCE `S256`. The user's
  "Email verified" must be on. The host must be reachable from the internet with a certificate the server trusts.

### To check with real providers

For each: the discovery is accepted; the first sign-in of an invited account leads to the enrolment, the second to the code; an
address of another domain is refused; the person giving up there comes back with `sso_failed`; a rotated key is picked up. Entra:
what `email_verified` looks like. Google: `hd`. Keycloak: `iss` in the callback (RFC 9207) and an unverified address.

## For `docs/JWT-CONFORMANCE.md`: the cabinet as a relying party

Tokens of a provider are read by `SsoTokens`, apart from the cabinet's own; neither is accepted in the place of the other.

| Requirement | Source | Here |
| --- | --- | --- |
| `iss` is exactly the issuer of the discovery | OIDC Core §3.1.3.7 (2) | yes, compared to the letter |
| `aud` holds the client, no untrusted ones | §3.1.3.7 (3) | yes; several audiences need `azp` |
| `azp` is the client when present | §3.1.3.7 (4, 5) | yes |
| the signature, by a key of the issuer | §3.1.3.7 (6) | yes, although the token comes over TLS |
| the algorithm is an expected one | §3.1.3.7 (7), RFC 8725 §3.1 | asymmetric ones alone; `none` and HMAC refused; the key fits the algorithm |
| `exp`, `iat` | §3.1.3.7 (9, 10) | yes, with 60 s of skew; `nbf` when present |
| `nonce` | §3.1.3.7 (11) | always required |
| `acr`, `auth_time` | §3.1.3.7 (12, 13) | not asked for: the second factor is the cabinet's |
| PKCE, one-time `state` | RFC 9700 §2.1.1, §4.7 | yes |
| mix-up of providers | RFC 9700 §4.4, RFC 9207 | the provider is in the encrypted cookie; `iss` checked, required when the provider announces it |

## For `docs/threat-model.md`

New trust boundary: **the identity provider of an organization**, a server outside the cabinet, chosen by a platform
administrator, whose word replaces the password for the addresses of its domains.

| Threat | What stands against it |
| --- | --- |
| A hostile or broken-into provider signs in as anybody of its domains | the cabinet's second factor; no `administration.all`; domains named by the platform administrator, each at one provider; the owner told of a new link |
| … for a person **without** an authenticator yet | nothing but the provider: it enrols one of its own (residual; the notice of the link and of the authenticator reach the owner's mailbox) |
| A forged or replayed answer, sign-in CSRF, code injection | `state` and `nonce` bound to the browser, PKCE, one use |
| A forged token | the rules above |
| The cabinet used to reach inner servers | public addresses only, no redirects, limits of time and size |
| The secret stolen from the database | encrypted with Data Protection, never shown, masked in the trail |
| An account prepared with another person's address | only an address its owner proved is linked |

Residual: a provider's administrator can sign in as a person of its domain up to the second factor; people who leave are
stopped at the provider **and** must be blocked in the cabinet, since open sessions, passwords and passkeys do not depend on it.

## Tests

`SsoTokenTests` (the token and the settings), `SsoTests` (over HTTP), both with `FakeIdentityProvider` of `ODC.Testing`;
`OdcApplication.IdentityProvider` stands behind the host's HTTP client. `CookieTests` does not collect the new cookie: `SsoTests`
checks its attributes. The client's English texts wait in `src/ODC.Client/src/locales/pending/sso.json`.
