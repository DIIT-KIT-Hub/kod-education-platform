# Sign-in with an organization's directory (LDAP)

## What was added

A person whose address belongs to a domain of a directory (Active Directory, OpenLDAP, 389 DS) signs in on the usual page
with that address and the **directory's** password. It replaces the password, never the second factor: a right one opens the
same pending sign-in. No account is created and nobody is synchronized. A directory is an `IdentityProvider` of the kind
`Directory`, kept on `/admin/sign-in-providers` with `administration.all` and the step-up, beside the OpenID Connect ones.
Code: `ODC.Modules.Identity/Auth/Ldap`; client: `features/admin/components/SignInDirectoryDialog.tsx`.

## Rules (do not break)

- **Where the cabinet connects**: only a host of `Authentication:Ldap:AllowedHosts`, asked before every connection. The list is
  the operator's, since a directory has a private address and `PublicAddresses` cannot guard it. An administrator of the
  cabinet cannot widen it; the page shows it (`directoryHosts`). Taking a host out stops the sign-in of its people: there
  is no fallback to the cabinet's password, nor when the directory is down.
- **TLS always**: `ldaps://` (636) or `ldap://` (389), which means StartTLS before anything else. No port, no path, no setting
  that turns the check of the certificate off. The certificate must name the host and serve TLS servers; it chains to
  `TrustedCertificates` when set, else to the system's store. Its revocation is not checked.
- **No text of a filter**: the client writes LDAPv3 itself (BER, `System.Formats.Asn1`), so a typed address is the value of one
  equality comparison. Never build a filter from text.
- **An empty password is never sent**: a directory answers "success" to such a bind.
- **The same work for everybody**: each attempt is one search by the service account and exactly one bind. Where the typed
  password must not be sent (no account, blocked, locked, nobody or two people found, permissions unknown) a random one goes
  to an entry that does not exist. A refusal takes `MinimumRequestDuration` at least. That a *domain* uses a directory may
  show by the time; which addresses have accounts does not.
- **Whose password stays the cabinet's**: a holder of `administration.all` in any organization, and an activated account
  that is not linked and whose address nobody proved. Their passwords never go to the directory. When an organization does
  not answer, the first is unknown and nobody is let in.
- **The link**: the first sign-in links the account with `objectGUID`, `entryUUID` or `nsUniqueId` (`user_logins`); from then on
  the person is searched by it, so an address given to a new colleague opens nothing. An account that awaits activation is
  activated by that sign-in, only while the directory names its address.
- The password of the service account is encrypted like a provider's secret, never shown, and asked for again when the
  address of the directory or the DN changes. No password is logged or audited.
- One's own password change answers `directory_password`. An administrator's reset works as with an OpenID Connect provider:
  the next sign-in through the directory activates the account again. To stop a person, block the account.

## Limits of guessing

They are stricter than the cabinet's own, so guessing here does not lock the person in the directory:

| From | Limit |
| --- | --- |
| one source | 5 free failures, then a wait of 30 s, doubling up to 15 min |
| browsers the account does not know, together | 4 in an hour, then a lock of 30 min with one try after each |
| a browser the person signed in on | 10 over the life of its cookie |

An attempt is reserved before anything is sent. One whose password was sent stays counted although no answer came; one the
directory never received is given back. **The operator should keep the directory's own threshold at 15 or more in a window
of 30 minutes or less**: a known browser may send ten wrong passwords and unknown ones four more in an hour.

## Settings (for `docs/CONFIGURATION.md`)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Authentication:Ldap:AllowedHosts` | empty: off | exact DNS names, no scheme, port, wildcard or IP address |
| `Authentication:Ldap:TrustedCertificates` | empty: the system's | PEM files of the authorities of the directories; a change needs a restart |
| `Authentication:Ldap:Timeout` | `00:00:05` (1–30 s) | one conversation |
| `Authentication:Ldap:MaxConcurrentChecks` | 16 | checks at once per server |
| `Authentication:Ldap:MinimumRequestDuration` | `00:00:01` | the least time of a refusal |
| `Authentication:Ldap:AccountLockThreshold` | 4 | failures of unknown browsers before the lock |
| `Authentication:Ldap:AccountWindow` | `01:00:00` | the window they are counted in |
| `Authentication:Ldap:AccountLockout` | `00:30:00` | the lock; the start refuses one not shorter than the window |

## API

- `POST /api/v1/sign-in-providers/directory-check` (step-up): tries the connection, 204 or 400. Without a password it uses the
  saved one, only for the saved address and DN.
- `/api/v1/sign-in-providers`: `kind`, `baseDn`, `mailAttribute`, `directoryHosts`; `/api/v1/profile/sign-in-links`: `isDirectory`.
- Errors: `directory_unavailable` (503, `Retry-After` 30 s), `directory_password`, `directory_host`, `directory_credentials`,
  `directory_base`, `directory_unreachable` (400).
- Audit: `auth.ldap-linked`, `auth.ldap-provider-created`, `-updated`, `-deleted`, `-checked`.

## Schema (master, `identity_providers`)

- `kind` text, not null, default `OpenIdConnect`, with the check of its values;
- `base_dn` varchar(512), null; `mail_attribute` text, null, with the check of its values;
- the check `ck_identity_providers_issuer` changed: it accepts `ldaps://` and `ldap://` for a directory.

## Pitfalls

- **Why not `System.DirectoryServices.Protocols`**: on Linux it is a wrapper of the system's `libldap`, where the callback that
  checks a certificate is not supported and `ldap.conf` or `LDAPTLS_*` may switch the check off. So there is neither a
  package nor a `libldap` to install.
- The attribute with the address must be writable by the directory's administrators only: whoever can change their own
  `mail` could take the account of a colleague who has not signed in yet.
- A directory must hold the address in the form the cabinet keeps (an ASCII mailbox, the domain in its IDNA ASCII form).
- References to other servers are not followed: name a host that holds the whole base (for a forest, one per domain).
- The client was tested against a small server of the tests only (`LdapTestServer`), not yet against a real directory.
