# CLAUDE.md — services/processing (the processing service)

A process of its own that parses other people's files for the cabinet: images become AVIF (libvips), .docx files PDFs
(LibreOffice). A bug in either library then meets a process without a database, keys of the cabinet or a way out. The
protocol, the limits and the settings are in `docs/pending/processing.md`. It has its own solution (`ODC.Processing.slnx`)
and the versions, analyzers and conventions of the repository's root.

- **Of the cabinet it references `src/ODC.Processing.Core` alone** (`ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_library`).
  The leaf library holds the encoding, the launch of the converter, the lanes, the protocol and the pinned authority: a
  change of a limit or a header is made there once, for both sides.
- **One way in** (`Hosting/ProcessingApplication`): port 8443, HTTP/2, a client certificate of the configured authority with
  an allowed common name (`ClientGate`, asked in the handshake and again by `RequestGate`). `/health/live` is no exception.
  No setting or variable opens another listener. Without its certificates it does not start (exit 2).
- **A body is read only by whoever holds a turn**, after its length was checked (`Refusals.HasLength`). Another kind of work
  (texts, say) is a route and limits in the leaf library, an endpoint with a lane of its own here, a method over
  `ProcessingClient` in the cabinet — and a check of the answer there.
- **The cabinet trusts nothing this service answers**: never move a check of a result here in place of the cabinet's.
- The log holds who asked, the address, the length, the status and the time: never a file's name or content. A header
  reaches it only when it has the exact form of a trace.
- Files of a conversion lie in a folder of its run under `Conversion:WorkFolder`, deleted after it; the start empties the
  service's folder there.
- Tests (`tests/ODC.Processing.Tests`) run the real service on a free port with certificates made in memory, and compare it
  with the library on `tests/fixtures/processing` (written by `generate.mjs` there).
