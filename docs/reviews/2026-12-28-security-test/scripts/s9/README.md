# S9 scripts — readers of signed files (document import)

All drive the live stack's `POST /api/v1/document-imports` (the only path that runs the cabinet's signature-verifier
readers on strangers' bytes inside the cabinet process). They sign in with the demo client library
(`tools/DemoData/lib/world.mjs`) and read secrets (demo password) from the environment — no secret is printed.

Run them through the pentest harness `run.sh`, which mounts `/tool` (the demo client), `/state` (the stream's state
folder, with `demo-data.json` and a `mat/` folder of generated material), `/scripts` (this folder) and `/out`
(writable). From Git Bash on Windows, invoke via WSL:

```
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash <run.sh> /root/pen-state/s9 <script> [args]
```

## Material generators

- `gen.sh` — OpenSSL 3 (WSL). Writes throwaway RSA keys and signed containers into `/root/pen-state/s9/mat/`:
  `env_cades.p7s` (enveloped CAdES-BES with `signing-certificate-v2`, attacker-chosen CN + a valid-format taxpayer
  number in the subject, self-signed untrusted issuer), `det_cades.p7s` / `det_other.p7s` (detached, over the right /
  wrong bytes), `env_nocades.p7s` (no `signing-certificate-v2`), `env_two.p7s` (two signerInfos), `doc.txt`, `doc.pdf`.
  Run: `wsl … bash <gen.sh> /root/pen-state/s9/mat`.
- `genrob.mjs` — Node, writes malformed robustness inputs into `/out`: deep/oversized/fan-out BER (`asn_*.p7s`), XXE /
  billion-laughs / deep XML (`xxe_*.xml`, `xml_deep.xml`), a valid CMS + trailing bytes (`env_trailer.p7s`),
  content/extension mismatches (`cms_as.pdf`, `pdf_as.p7s`).
- `genzip.py` — python3 (WSL), writes malformed ASiC/ZIP containers into `/out`: declared-size and total-size zip
  bombs, 101 entries, duplicate names, path traversal, a bad signature entry.

## Drivers

- `imp.mjs <account> <trial|commit> <file[:name]> …` — one import, prints the JSON report. Quick single probe.
- `battery.mjs <account> [casesFile]` — ONE sign-in, runs every case in `/scripts/<casesFile>` (default `cases.json`),
  prints one compact line per case (`label: status acc/ref format[verdict/reason:level:timeSource] (ms)`). Conserves
  2FA codes. Trials only (`commit:false`).
  - `cases.json` — honesty battery (6 cases).
  - `cases_rob.json` — robustness battery (16 cases: ASN.1, XML, ZIP, mismatch, trailing bytes).
- `commit_lifecycle.mjs` — **never ran to its end: every import met the hourly limit, so it has no results.** It commits the
  self-signed container and then reads the card, the protocol and the public page, tries send/annul/delete/edit, compares
  the download with the upload, and imports the identical file and the one with trailing bytes. It archives what it
  committed and prints the numbers. It does not read as another person. Needs three free imports of the hour.

The limit is 20 imports an hour per person, trials included: both batteries together are 22.

## What was left in the stack

No documents: every import that was processed was a trial. The generated material, with throwaway private keys, lies in
`/root/pen-state/s9/{mat,out}` on the WSL machine, not in the repository. Details: `streams/s9-signature-readers.md`.
