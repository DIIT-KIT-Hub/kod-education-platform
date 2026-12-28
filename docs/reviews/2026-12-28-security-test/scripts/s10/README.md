# Scripts of stream S10 (the browser side)

Run through `run.sh` (see the rules of the test) unless noted. None prints a secret.

- `headers-and-bundle.mjs` — anonymous: headers of 22 addresses, every script and style of the client, source maps, patterns of secrets and hosts.
- `return-addresses.mjs` — no network, plain Node on the developer's machine: hostile return addresses through `safeReturnUrl` and the installed router. Argument: the folder of `src/ODC.Client`.
- `account-view.mjs [chat]` — as the stream's employee: the fields of the auth context and the lists, the addresses behind the administration pages; with `chat`, the request of `?with=` (the chat it creates is deleted at once).
- `open-lists.mjs` — as the same employee: the four lists of the menu that answered 200.
