# S9b scripts — signature readers, second pass (real material)

Drive `POST /api/v1/document-imports` with real qualified samples and altered copies, recording only
`verdict/reason:level:timeSource` (never a byte, name or РНОКПП of a sample). Report:
`../../streams/s9b-signature-readers-real.md`.

**No secret and no sample bytes live in this folder.** Generators read the samples from the fixtures folder at run
time; altered copies are written only under `/root/pen-state/s9b/out` in WSL (deleted at the end of the run).

## Files

- `batt.mjs` — one sign-in, runs a `casesX.json` list of import trials/commits, prints one compact PII-safe line per
  case. Copied verbatim from `../s9/battery.mjs`. Usage (inside the Node container via `pentest/tools/run.sh`):
  `run.sh /root/pen-state/s9b batt.mjs <account> <casesX.json>`.
- `casesA.json` — baseline (12 unaltered samples) + 6 core tampers.
- `casesB.json` — detached baselines (correct pairing) + the rest of the byte/container tampers (CMS/PAdES/XAdES/ASiC).
- `casesC.json` — PAdES incremental-update (shadow) attacks on a real signed PDF + CMS multi-signer / chain-to-own-CA /
  internal-AIA (SSRF watch) / 100 & 101 signers.
- `casesD.json` — container & request-level & robustness: nested/traversal ASiC, zip & BER & XML bombs, duplicate file
  in one request, 21 files.
- `casesE.json` — self-signed (committable, Indeterminate) trial + two commits + 121 MB over-limit + identical re-import.
- `probe_committed.mjs <id…>` — card / import detail / protocol / lifecycle refusals / recheck / byte-for-byte download /
  verification-code / reads-as-others / archive, for already-committed docs. No new commits.
- `pubpage.mjs <id…>` — read the anonymous public verification page (`/api/v1/verification/{code}`) for committed docs.

Generators (kept in the session scratchpad, not here, as they write under `/root/pen-state`):
`genmut.py` (byte/zip tampers), `genpdf.py` (PDF incremental updates), `genc.sh` (openssl/cryptography CMS multi-signer
and own-CA chain), `gens.sh` (self-signed committable CAdES + 121 MB file). They take `(samples_dir, out_dir)`.

## Accounts used (one battery per account per hour; import limit 20/h/person)

`clerk` (A), `i.danyliuk` (B), `i.tymoshenko` (C), `n.didenko` (D), `z.doroshenko` (E + probes). Reads-as-others:
`h.humeniuk` (ORG), `h.stelmakh` (FUND), `external` (guest).

## Committed artefacts (imported docs cannot be deleted — archived at the end)

Two self-forged (own throwaway key, Indeterminate/UnknownIssuer) docs in ORG, owner `z.doroshenko`, now `Archived`:
`2026/000679` (`01a2ba68-92ef-7c9a-b042-c5393892bebb`), `2026/000680` (`01a2ba68-96a5-701e-a107-a668be6f06fb`).
