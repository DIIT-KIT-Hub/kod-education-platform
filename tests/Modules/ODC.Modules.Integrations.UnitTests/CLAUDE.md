# CLAUDE.md — ODC.Modules.Integrations.UnitTests

The tests of the module Integrations. The commands, the PostgreSQL databases, the helpers and the rules every test
project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Integrations.UnitTests/ODC.Modules.Integrations.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Integrations.UnitTests -c Lead --no-build
```

## What is tested

- API keys: the token's form and hash, the rules of a creation (members only, scopes one holds, the lifetime, the limit),
  the owner's e-mail without the secret, one's own keys and those of the organization, the end of a restored master's
  keys, every address of `ApiKeySurface` being a real endpoint that needs no fresh confirmation;
- webhooks: the rules of an address, the public events of a progress, the pauses and the end of a delivery, what switches
  a webhook off, the signature, the slices (the secret shown once and kept protected, the limit, a taken name), a message
  delivered twice queued once, the sender's outcomes and lease with a scripted server, the retention;
- SCIM: the persons and changes of Entra ID and Okta read, the filters and versions (`ScimProfileTests`), the addresses the token
  opens, none of them open to an API key (`ScimSurfaceTests`), the rules of a connection (`ScimConnectionSliceTests`);
- MCP: the messages of the protocol and their errors, the schemas and the arguments of the tools, the pages and the limit of
  an answer, what the audit trail and the log name, the guards of the address.
- the jobs' addresses (`Exchange/ExchangeTests`): a person's own jobs alone (nobody else's, an administrator's neither), an
  order and its request key, one confirmation of a checked import, the workbook of its problems, removal, and a file
  refused when it is not ready, is over, lacks the export's permission or its seal does not match its row.

The authentication itself is tested over HTTP: `ODC.IntegrationTests/Modules/Integrations`.
