# Acting on several documents

A person signs, approves or acknowledges up to 50 documents of the tab «Очікують на мене» in one go. There is no bulk
endpoint and no shortcut on the server: every document goes through the same requests, checks, audit entries and limits
as when it is opened alone.

## What the register gives

`DocumentListItemDto` has two more fields, filled without another query:

- `canAct`: the document waits for the current user (`awaitedRole`) and they hold the permission of that role —
  `documents.sign` for a signature, `documents.view` for an approval or an acknowledgement —, like the card's actions;
- `submittedAt`: the sending the row shows. A decision names it, so a document sent again since is refused with 409
  `document_changed`, that document alone.

The client keeps the chosen rows over the pages and filters of the register (`useDocumentSelection`), drops one whose row
changed, and offers an action only when every chosen document asks for it (`lib/selection.ts`).

## How several documents are signed

`SeveralSigning` (`features/documents/components`): the review (number, title, file, format, a link to each document, the
check box «Я переглянув(ла) перелік і підписую ці документи»), the key, then `inTurn` signs one document after another with
`signDocument` (`shared/signing/documentSignature.ts`):

1. the signing turn (`POST …/signing-session`); a profile other than the reviewed one refuses the document;
2. the file and its SHA-256, the previous signed version and its SHA-256;
3. the signature in the worker, through its existing messages;
4. the upload; a document that was not signed gives its turn up.

`signDocument` follows `SigningWizard`: a change of the checks of one belongs in the other too.

## Rules

- The key is read once and lives only in the worker of this window. It is released when every document is signed, after an
  unexpected failure, after 5 minutes without a movement (`keyIdleLimit`), when the key's step, the window or the page is
  left. While some documents are refused it is held for «Підписати решту».
- One refused document never stops the others, and nothing is tried again by itself. No connection or an ended sign-in
  stops everything.
- After a 429 or 503 the next document waits as long as `Retry-After` says, at most 10 seconds.
- The taxpayer number is confirmed once, before the first document.

## Limits

| Setting | Before | Now | Why |
| --- | --- | --- | --- |
| `RateLimits:EuSignProxy` | 240 a minute | 480 | a signature sends up to eight messages to the providers: 400 for 50 documents |
| `RateLimits:Api` | 300 a minute | 400 | those messages count there too, beside five requests per document |

`document-signatures` and `document-decisions` still let one request of a person run at a time. The table of
`docs/CONFIGURATION.md` needs the new defaults; an installation that sets these limits itself keeps its own values.

## Pitfalls

- An upload whose answer was lost may have been stored: the next try is then refused by the server, and the register
  shows the truth.
- The most documents at once is `maxSelected` of the client; `SeveralDocumentsTests` holds the limits to the same number.
