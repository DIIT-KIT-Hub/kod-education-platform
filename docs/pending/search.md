# Search in the texts of documents

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

The register finds documents by the words of their files. The feature is `Documents/Search` of the module Documents.

| Address | What it does |
| --- | --- |
| `GET /api/v1/documents?Content=true&Search=…` | also looks in the texts; rows found there carry `snippet` |
| `GET /api/v1/documents/search-index` | how many files are indexed, pending, without text, unsupported, failed (`documents.manage`) |
| `POST /api/v1/documents/search-index/rebuild` | has them read anew, 204 (`documents.manage`; 5 an hour per person) |

Changed answers: `DocumentListItemDto.snippet` (`text`, `annexId`, `annexNumber`), `DocumentFileInfoDto.textStatus` and
`isTextTruncated` (null for a guest); the export takes `content`. A search in the texts counts in the limit
`RateLimits:ExpensiveReads`. Audit action: `documents.reindex-requested`. No new permission and no new error code. Both new
addresses are closed to API keys; a key that reads the register may search the texts.

Settings `Documents:Search`: `Period` (5 min, between rounds; a new file wakes the work at once), `BatchSize` (50 files of an
organization per round), `LongestPause` (5 s; the rest after a file is as long as its reading, at most this).

## Migration (organizations' databases only)

```sql
CREATE TABLE document_texts (
    document_id uuid NOT NULL,
    file_sha256 character(64) NOT NULL,
    state character varying(…) NOT NULL,          -- Indexed, NoText, Unsupported, Failed; the check of the enum convention
    failure_code character varying(32),
    text text,
    is_truncated boolean NOT NULL,
    extracted_at timestamp with time zone NOT NULL,
    extractor_version integer NOT NULL,
    attempts integer NOT NULL,
    next_attempt_at timestamp with time zone,
    content tsvector GENERATED ALWAYS AS (to_tsvector('simple'::regconfig, translate(coalesce(text, ''), '._-–—/\@:;,+*~&?!=%#<>|^$"''’‘ʼ`«»“”„()[]{}', '                                          '))) STORED,
    CONSTRAINT pk_document_texts PRIMARY KEY (document_id, file_sha256),
    CONSTRAINT fk_document_texts_documents_document_id FOREIGN KEY (document_id) REFERENCES documents (id) ON DELETE CASCADE
);
CREATE INDEX ix_document_texts_content ON document_texts USING gin (content);
```

`dotnet ef migrations add` writes all of it from `DocumentTextConfiguration`. The table starts empty: the background work fills it.
The master does not change.

## Rules

- **A text belongs to a file, not to a document**: the key is the document and the SHA-256 of the file. The search joins the
  digest of the version the reader is shown (`DocumentVisibility.GetWithheldAsync`), so a text of another version never
  matches and never gives a snippet, even before the index follows a new file.
- **The visibility comes first**: `DocumentTextSearch.Find` takes the query of the documents the person sees. A guest does not
  search the texts (403) and is not told their state.
- **An annex** has a text of its own. It is a row of its own when annexes are shown; otherwise its main document is found and
  the snippet names the annex.
- The index heals itself: `DocumentIndexer` compares the digests, so a restore, an import or a missed event needs nothing. One
  server works on an organization at a time (an advisory lock). A better extraction raises `DocumentText.CurrentVersion`.
- The words: at most ten, cut at `DocumentTextConfiguration.Separators` on both sides, all of them required, each a prefix.
  Changing the separators is a migration (the generated column).
- Snippets are plain text with U+E000 and U+E001 around the found words; the extraction removes both from the files. The client
  draws them as `<mark>` elements, never as HTML.
- The content is never logged nor audited (`[AuditIgnore]`), nor are the searched words.
- The model holds a `tsvector`, which EF Core InMemory refuses: tests on that provider use `InMemoryModel`.

## Limits

- No OCR: a scan without a text layer has no text. PDF, DOCX, XLSX, ODT, ODS and TXT are read; other formats are "unsupported".
- The configuration is `simple`: PostgreSQL ships no Ukrainian dictionary, so word forms are found by their beginning only.
- At most 1 MB of text per file, less when it has too many different words for a `tsvector` (1 MB as well).
- PDF: the limits of the signature checks (`PdfLimits`) and two files at once per server. An encrypted or damaged file is "failed".

## Threat model

- **The extracted texts lie in the organization's database unencrypted**, while the files are encrypted at rest. Whoever reads the
  database or an unencrypted dump reads up to 1 MB of every document. The cabinet's own backups are encrypted.
- Files are hostile input: XML without DTD and within limits of unpacked size, the bounded PDF reader, any failure ends as the
  state of that file.
- A call through the mediator (not over HTTP) does not pass the rate limit of the search.
