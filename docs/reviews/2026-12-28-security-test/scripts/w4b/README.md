# Scripts of stream w4b (the fixes tried again, integrations)

Run like every stream's probes, through the shared runner beside the stack (`RULES.md` of the test: a Node container on the host
network with the site's authority, the demo password in `ODC_DEMO_PASSWORD` and the stream's state folder as `/state`). None holds
a secret. The stream was cut short when the host ran out of memory, so some of these were written and never run.

**Do not run the race scripts or `cleanup-keys.mjs` against data you want to keep.** To make room they delete every webhook of the
organization and end every API key of the account they sign in as, not only the ones named `w4b-*`. Limit them to their own
names first.

| Script | What it does | Ran |
| --- | --- | --- |
| `lib.mjs`, `ids.mjs`, `gen.mjs` | the shared client, the identifiers of the demo data, generators of hostile files | — |
| `p1-admin.mjs` | S3-01: the audit log's first and last day, each end alone, per trail | yes |
| `p1-races.mjs` | S5-01: twenty webhooks at once against the limit | yes |
| `p1-races-keys.mjs`, `p1-keys-race3.mjs` | S5-01: twenty API keys at once against the limit | yes |
| `p3-mcp-surface.mjs` | S5-02 and Part 3: MCP's tools, its batch and minute limits, the closed addresses of an API key | yes |
| `cleanup-keys.mjs` | ends the keys the races left | yes |
| `dbq.sh` | a read-only count in the stack's database | yes |
| `p1-s7-guest.mjs` | S7-01: a guest begins a one-to-one chat by an identifier, then with the whole address | no |
| `p1-uploads.mjs` | S3B-01, S3B-02, the workbook's shared strings, S10-04: the hostile uploads | no |
| `gen-cms.sh`, `p1-s9.mjs` | S9-01: a self-made CMS signature with and without bytes after it, imported | no |
