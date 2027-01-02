# CLAUDE.md — ODC.Modules.Documents.UnitTests

The tests of the module Documents: `Documents/` (the slices and the aggregate), `SavedRoutes/`, `Signing/` (verification, trust list,
relay, signing tool), `Support/` (worlds and files only these tests use) and `Fixtures/` (samples to sign; the real
signatures are there only encrypted: `docs/signing-samples.md`). The commands, the PostgreSQL databases, the helpers
and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/Modules/ODC.Modules.Documents.UnitTests/ODC.Modules.Documents.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/Modules/ODC.Modules.Documents.UnitTests -c Lead --no-build
```

## What is tested

- the document slices on **PostgreSQL** (`Support/DocumentWorld` on top of `TwoOrganizations`, `DocumentTestBase`, a
  manual clock, a scripted verifier `ScriptedSignatureVerifier` reading `SIG:serial,…` files): lifecycle, signing chains
  and turns, annulled signatures, a document read in parts inside one repeatable-read snapshot (`DocumentReadTests`: no
  statement joins two collections, a list is no transaction);
- the import of documents signed elsewhere: the verdicts with a clock of their own (`Signing/SignatureInspectionTests`), the
  slices over the real inspection (`Documents/DocumentImportTests`, `DocumentWorld.Inspector`), files made by
  `Support/SignedElsewhere` and the real samples (`SignatureSampleTests`);
- the mandatory taxpayer number (no turn, no signature without it, the verifier never asked; no signature under a number
  the account has not confirmed — `DocumentWorld` persons are confirmed, `DocumentWorld.SetTaxNumber` changes that;
  `TaxNumberConfirmationTests`: the statement line by line — the cabinet's name and address, the number, the account's
  e-mail and identifier, the time —, the same bytes on a server with another `Email:SiteUrl` and a token whose lengths
  do not fit read as nothing (review R2-X04), a statement naming a former address confirming nothing, only an enveloped
  CAdES signature of the cabinet's challenge, made with a key of `TestAuthority` and checked by the real verifier
  through `ScriptedSignatureVerifier.Inner`, binds it — a changed, expired or foreign token, a number changed since,
  other bytes, a detached signature and another person's key bind nothing, a number another account confirmed is refused
  as taken only after the key proved it, a document signature never binds; a binding keeps the signed statement and the
  signature as evidence and tells every other account holding the number, naming neither the account nor the number —
  review R2-W02 —, only at proven addresses and at most ten, counted in the audit entry — R2-Y02, R2-Y03 —, a refused
  one keeps and tells nothing but is audited as `signing.tax-number-taken` — R2-Q01; a challenge only for a proven
  address — R2-Y01 —, a statement confirming once, the statement judged at its receipt whatever time the signer's clock
  wrote, a stale save of the account failing instead of clearing the confirmation, the signed statements read and
  downloaded by a platform administrator only, audited — R2-W03, R2-V03);
- access (`DocumentVisibilityTests`: every ground at once, what each person sees written out by hand, and the union in the
  SQL — a new ground adds its person and documents there; `FormerMemberAccessTests`: a person who left sees, signs and changes only what they were admitted to after
  leaving, is let in again only by being put on a route again — not by a draft saved with them on it — and is told only
  of the documents they see; `DocumentAccessTests` and `DraftAndNestedAccessTests`: a draft opens to its signers only when
  it is sent, a permission counts where a position grants it — OBJ-09, TEN-07; `CorrectedDocumentAccessTests`: a signer
  sees the version they were sent until a corrected document is sent again, R2-C02; `SubmissionLimitsTests`: the budgets
  of sending, set through `DocumentWorld.RateLimits`, R4-C04, and that a save refused for its file — its type, its
  content, malware — is no sending, while a used-up budget has no file scanned or stored, R2-D04);
- routes with stages and roles (`DocumentRouteTests`, `RouteDecisionTests`: a route of approvals alone ends approved, a
  refusal returns the document, nobody decides out of turn, in another role, on another sending or on what they do not see);
- what stands around a document (`DocumentRegisterTests`: the filters, the people and units offered, the export and its
  audit entry — typed cells, the filters as facts without the searched text, the limits of a person and of a job; the files
  are read back with `Support/SavedFiles` —; `PrintedSheetsTests`: the sheet of signatures and the protocol say what their
  pages say, to the same people; `DocumentHistoryTests`, `DocumentCommentTests`, `DocumentViewTests`: a participant reads only what happened
  since they were put on the route, the views are the author's and the managers'; `DocumentCardTestBase`);
- saved routes (`SavedRouteTests`: a route kept and replaced whole, a personal one its owner's alone, shared ones kept by
  `documents.routes` and taken back to whoever takes them, names and limits per list — a name lost to a race too —,
  people who left, were blocked or are unknown shown as unable to sign, a person of another organization described
  while nobody is copied or admitted — `DocumentWorld.PermissionsElsewhere` gives the permissions of someone the tests'
  database has no copy of —, the list read with the same number of statements whatever its size;
  `SavedRouteDomainTests`). That another organization's route is out of reach is `IsolationMatrixTests`' matter: the unit
  tests keep both organizations in one database;
- types of documents (`DocumentTypes/`: `DocumentTypeTests` — the built-in ones, unique codes, names and templates, a type in
  use, what a signer and a guest read —, `DocumentFieldsTests`, `NumberTemplatesTests`, `DocumentNumberTests`: own numbers
  without gaps, also under registrations at the same moment and after a rollback), tags and links (`DocumentTagTests`,
  `DocumentLinkTests`: nothing of a document the reader does not see). `HasData` writes the built-in types only once, so
  the reset between tests keeps those rows and puts them back as they were (`PostgresServer.BuiltInTypesOnly`);
- deadlines (`DeadlineTests`: the rules of days and stages; `DocumentDeadlineTests`: who moves one, the register, the
  overview; `DeadlineReminderTests`: ahead, on the day, daily up to the limit, a lost race for a mark, an organization that
  fails);
- several documents at once (`SeveralDocumentsTests`: what the list offers, fifty decisions one after another, the messages
  to the providers for fifty signatures within the limits);
- the verification protocol and the public code (`DocumentVerificationProtocolTests`, `DocumentVerificationCodeTests`: who
  creates, reads and revokes it, one in force, the state shown to the public; `VerificationAddressTests`);
- documents with annexes (`DocumentPackageTests`, `PackageActingTests`) and the search in the texts (`DocumentTextSearchTests` on
  `Support/SearchIndex`: the letters a scan and a keyboard mix up found as one, a word in any of its forms; `SearchTermsTests`: the
  very queries, by the real dictionary of `SharedWordForms`);
- the text of files as real writers make them (`TolerantPdfReadingTests`: a scanner's table, a key twice, a wrong length, a file
  protected only from copying — `Fixtures/encrypted`, written by LibreOffice —, each still refused by the check of a signature;
  `TextCorpusTests`: a folder of real files named in `ODC_TEXT_CORPUS` read by the cabinet's own extraction, skipped without it:
  `tools/ScanAccuracy/README.md`);
- the data read from a file for its card: the rules as pure functions (`Documents/CaptureFinderTests`, texts in
  `Support/CaptureSamples`), who gets them and that nothing is kept (`Documents/CaptureTests`), the comparison with the
  contract and the possible duplicates (`Contracts/DocumentCheckTests`);
- who acts for whom (`Substitution/AbsenceTests`, `Documents/ReassignmentTests`), the seal (`Documents/SealTests`,
  `Signing/SealCertificateTests`) and signing without an account (`External/`: the visit's surface, the codes, the settings, wrong
  keys and what ends an invitation);
- registration (`Registration/`), resolutions (`Resolutions/`: lists, reminders, work) and acquaintance (`Acquaintance/`: rounds,
  confirmations, the sheet);
- cases (`CaseFiles/`: the nomenclature, retention, filing, acts, the destruction, archives, the check of kept files), contracts
  (`Contracts/`) and counterparties (`Counterparties/`);
- stages that depend on the document (`Documents/StageConditionsTests`, `ConditionalStageTests`), the annulment by agreement
  (`Documents/AnnulmentTests`) and citizens' appeals (`Appeals/`: access, deadlines, reminders, the report, the work);
- files the server makes (`Templates/`, `Composition/`: the PDF of a written text, the converter as a process) and the packs
  (`Packs/`);
- uploads refused for malware (`DocumentMalwareTests`);
- the files of documents (`DocumentFileRulesTests`: the accepted types, each with a known signature);
- the domain (`DocumentTests`: routes, rejection, the signature chain); the server's signature check
  (`DocumentSignatureVerifierTests` with `TestAuthority`: the certificate must carry the account's taxpayer number,
  CAdES, appended chains that keep every earlier signer whole with its unsigned attributes and the certificates, PAdES,
  ASiC-S, ASiC-E with its manifest and appended containers, RFC 3161 time stamps of a trusted or unknown authority,
  PAdES B-LTA with document time-stamps for one and two signers and the time-stamps refused — no token, a changed
  signature, other bytes, no time-stamping key usage, an unknown authority, a change hidden in their update —, an ASiC
  container carrying anything its signatures do not cover refused, its package manifest giving media types only (review
  R3-C02), a container that is more than the entries its directory lists — a hidden entry, another local name, a comment, a
  folder — (R3-D03), names percent-encoded in a manifest (R3-D01), a time-stamp without its service's certificate (R3-D02),
  a PDF too
  complex or broken to read, a busy server);
- time-stamp tokens (`TimeStampTokensTests`: a token verified whatever the form of its authority's usage, never without
  the time-stamping usage, nor of other bytes, changed or naming another certificate — review R3-C01 —, one
  without its service's certificate verified with the listed one by the same rules, R3-D02);
- XML signatures (`XadesSignatureTests` with real ECDSA/RSA signatures written by `Support/XadesFixture`: detached,
  enveloping objects canonicalized or base64, an object no reference covers refused in a container (review R3-D03), escaped names, several files by name, ASiC-S/E with XAdES inside and
  appended containers that keep every earlier signature whole, a changed value or signed property, properties not
  covered or naming another certificate, signature wrapping among twenty thousand identifiers, a signature time-stamp —
  `Support/TimeStamps` —, an unknown method, XML beyond its limits — size, nodes, depth, references, objects, the
  deadline, the bytes processed — and a busy server; hundreds of references to one huge base64 object refused quickly, a
  reference of the signed properties' type to anything else, an object bound as a file decoded within the budget; a
  signature of the national algorithms refused by the same structural checks before the library is asked —
  `NoNationalLibrary` records the calls; an appended container's signatures file kept whole with the new
  signature inserted among the root's children — before, between or after the earlier ones —, while other line breaks or
  a byte order mark, another root attribute or namespace, reordered signatures, text or a comment between them, a
  signature inside an earlier one or taking its identifiers, quotes, white space in a tag or a character reference are
  refused — and `XadesDocument.Inserted` itself);
- real qualified signatures (`SignatureSampleTests`: every format, type, level and algorithm the cabinet offers and a
  second signature of either algorithm appended to every cumulative one — 198, `docs/signing-samples.md` — made with a
  qualified key by `tools/SampleSigner` into the git-ignored `Fixtures/signed`, verified with the IIT library — ASiC by
  `ASiCVerifyData`, the XAdES signer named by `XAdESGetSignerInfo` —, an appended one against its previous version, and
  refused for other bytes, over a version that already holds it and for another taxpayer number; skipped until a person
  made them or the build server unpacked them from the encrypted `Fixtures/signing-samples.enc` —
  `tools/SigningSamples/archive.mjs`, secret `SIGNING_SAMPLES_KEY` of the environment `signing-samples`, only in runs of
  the protected branches, then they must pass: `Required.SkipWithoutSigningSamples` with `ODC_SIGNING_SAMPLES` —; a test
  names the missing ones);
- what a PDF signature's incremental update may change (`PdfIncrementTests` on `Support/PdfFixture`, PDFs written as
  text with real cross-references and byte ranges: an invisible IIT-like signature and its B-LT validation data
  accepted, B-LTA document time-stamps with validation data before and after them, one or two, accepted and every other
  change in their update, a range that leaves anything out and a signature in their place refused, every shadow attack
  refused, cross-references that do not list exactly the update, the limits of the reader — 300 000 nested arrays, Flate
  bombs, values, bytes of strings, sections, the deadline —, objects laid over one another refused within little memory
  and built once per check, a `startxref` hidden in a comment or a last `%%EOF` before it refused, a stream length
  naming a stream or a cycle refused without a crash, the comparisons and revisions counted, the memory of a check
  bounded, a file that does not begin with its header or end as viewers read it and a linearization claiming the whole
  file refused — its `/L` and the first object's header in any numeric form, an `/L` no direct whole number —, a number
  the signed version freed compared with its last definition when an update defines it again (the reviewer's free-entry
  attack of either generation, with its control), a free entry after the signed version and a number in use given
  another generation refused, a hybrid file's stream deciding what its table frees and the two ambiguous cases refused,
  validation data adding only what the document security store reaches (also through a cross-reference and an object
  stream), a trailer `/Size` that would hide an object refused, a copy of the document information taken only while
  nothing — the update, a trailer, the signed version, a freed number's last definition — refers to it (review R7-Y05),
  a freed number defined again only under the generation of its last definition (R6-Y02), a trailer naming as the information a number nobody writes accepted only where the signed version has none, as the IIT library signs a PDF without information, XMP metadata compared at any
  depth — a changing property only where properties stand —, the busy gate; `PdfParityTests`: every file of
  `tests/fixtures/pdf-parity`, written by the client's `src/test/pdfParity.ts`, decided by `PdfInspection` with the
  error its `manifest.json` names — the client's `pdfParity.test.ts` reads the same files, review R6-Y01; every rule
  against a file pdf.js would rebuild has a file there, review R6-B01, and so has every form of common writers the readers
  take, with the forms beside it they refuse, review R6-D02);
- the IIT library itself (`IitSignatureVerifierTests`: the shipped modules start with the trust list in a store of their
  own, a certificate of another CA or naming other servers never reaches the library, one imitating a listed CA is
  refused by it, the meaning of its errors, a time-stamp of an authority the list does not name never reaching it, a
  token given to it as a detached signature of its content; only plain access points given to it — every one of the
  shipped list is —, the servers a status check would ask, and online only when each resolves to public addresses only,
  with a fake resolver, an XML signature only when no server it may ask leads inside, an error of the status while a value
  is checked verifying nothing; `IitSignInfoLayoutTests`: the packed `EU_SIGN_INFO`; `IitManifestTests`: every shipped file
  matches `Native/iit/manifest.json` — `ODC_UPDATE_IIT_MANIFEST=1` rewrites it for a new release —, `provenance.json`
  names a source of every browser script and an archive of every group of native modules — R7-Z02 —, the embedded copy
  is the file, a changed or missing module is named, no settings file of the library is shipped but the empty
  `ospus.ini`; `DstuSampleTests`: a real ДСТУ signature of `Fixtures/dstu-sample.txt` verified by the library, skipped
  until a person signed the sample with a qualified key or the archive brought it, as above —
  `src/ODC.Web/Native/iit/README.md`);
- the trust list (`TrustListTests`: the shipped list valid, damaged or signed files refused; `TrustListRefreshTests`: the bundled copy, the cache, a refresh that replaces only with a valid,
  changed list over HTTPS within its size, a list bringing a new CA certificate or a new server of a provider held until
  the operator approves the very list reviewed — audited, the approval kept in the master database on **PostgreSQL** (an
  approval racing another that shares a certificate keeps the rest of its list: review R5-V08 — the other transaction
  commits only once `pg_stat_activity` shows the approval's `INSERT` waiting for its lock, R5-Y08), then taken by
  another server with a cache of its own, at its refresh or as soon as it is asked for the held list —, a held list
  forgotten when the source goes back, removals without approval);
- the relay's lane (`RelayLaneTests`: no more exchanges at once than `Signing:ProxyConcurrentRequests`, a late one
  refused after its wait, one person refused at once beyond `Signing:ProxyConcurrentRequestsPerPerson` while another is
  served, four people with whole shares leaving turns to eight more (`Signing:ProxyExtraRequests`), a turn given back
  going to a person without one first, an answer the browser does not read ending the connection after
  `Signing:ProxyWriteTimeoutSeconds` and giving the turn back, a smaller answer to a `GET`, the settings' ranges —
  review R4-Y02; a body sent slowly holding no turn and refused at `Signing:ProxyReadTimeoutSeconds`, counted in the
  person's share, the memory all bodies share with a small message always fitting — R4-Z01 —, one log line a minute per
  kind of refusal — R4-Z04);
- the hosts and ports the relay may contact (`SigningOptionsTests`; the check of the address itself is the platform's:
  `PublicAddressesTests` of `ODC.Platform.UnitTests`);
- the files the signing tool keeps (`SignedFileTests`: nothing kept for a signer without a taxpayer number or with one
  they did not confirm — R7-W04 —, the index of the quotas carrying the sizes — R4-Q07 —, only verified signatures kept
  — several files outside XAdES and ASiC-E, a level of another format and refused checks leave nothing, XAdES of several
  files checked by name and kept with them, a broken document time-stamp or one of an unknown authority among them —, an
  ASiC-E of several files checked against each file, quotas that parallel saves cannot pass together
  (`ScriptedSignatureVerifier.During` holds one save in its check; eight saves under way at once on contexts of their
  own hold no more than the quota, the rest refused, and every held one then kept; a session of `DocumentWorld.As` on a
  context of its own gets a `MasterDbContext` of its own too, like a request — review R7-Y01 —, while the sessions
  sharing `Db` share `World.Master`) and reservations started at the same moment — one person's against their quota,
  several people's against the organization's — never hold more than it, reservations that expire, the server's lane
  (`signing_busy`), the copies of a person who left deleted after the retention unless they come back, legacy unverified
  rows not counted, owner-only access, the audit, a save cut off or failed after the commit keeping the row with its
  files, one before the commit keeping nothing, a file the disk refuses to delete stopping neither the deletion nor the
  other files — review R3-C04; `SignedFileLimitsTests`: every limit from `MaxFilesMegabytes`, the
  endpoint's request size and rate limit, the per-person partition; `SignedFileNameTests`);
- the sweep of stored files no row names (`StoredFileOrphanTests`: the platform's mechanism on this module's rows — the grace, the
  lock, the limits of a round, the cursor, a storage in trouble, every key column asked in one snapshot);
- the gate of the IIT library (`IitGateTests`: document signatures before the tool);
- the signing findings of the audit of 2026-12-22: the level read from the signature, forged authorities carried in one
  (`TestAuthority.Impostor`: the same name and key identifier, another key), signed attributes, container names and weak
  keys (`DocumentSignatureVerifierTests`, `XadesSignatureTests`), `QualifiedStatementsTests`, `CertificateStatusTests`
  (OCSP answers and revocation lists written by `StatusFixture`, stub servers; the good state of a listed certificate
  remembered for an hour, a person's never: review R3-C06), a file replaced during the check
  (`ScriptedSignatureVerifier.Meanwhile`), the turn and the lane (`DocumentSigningTests`). `SignatureSampleTests` compares
  the level found with the one in every real sample's name.
