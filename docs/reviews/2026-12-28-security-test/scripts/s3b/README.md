# Scripts of stream S3b

Run inside WSL beside the stack: `bash r.sh PROBE.mjs` (through the shared `run.sh`; state in `/root/pen-state/s3b`).
Order: `00-recon`, `00c-fix` (fixtures), then any probe. Imports are trials.

| File | What it does |
| --- | --- |
| `gen.mjs`, `lib.mjs` | builders of files; cached sign-in, patient requests, redacting log |
| `r.sh`, `run-all.sh`, `stage.sh` | run one, run several, copy the repository's fixtures to the state folder |
| `state.sh`, `leftq.sh` | read-only look at the stack; read-only count of leftovers |
| `00-recon`, `00b-types`, `00c-fix` | permissions, types, author units |
| `01-names-types`, `10-http-shapes`, `09-size` | names, types, multipart shapes, limits, ranges, absent lists |
| `02-images`, `11-images-real` | images. `02` overwrites the photo of `i.ivanenko` |
| `03-eicar`, `08-other-paths`, `08b-tickets` | the scan and types on chat, documents, annexes, tickets; the signing tool's refusal |
| `04-xlsx`, `12-xlsx-real` | spreadsheet imports. The `grow` mode of `12` was never run |
| `05-docx-template` | templates (S3B-01) |
| `06-import`, `06b-codes` | import of signed files. S3B-02: add the part `Items[0].File=0` |
| `07-pdf-download` | PDFs as documents. Its entity-tag and content-range output is wrong; use `10` |
