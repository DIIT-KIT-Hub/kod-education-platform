# DemoData — a full demo cabinet through the API

`seed.mjs` fills a cabinet with what an organization accumulates in months of work — documents in every state, routes,
registration journals, resolutions, acquaintance rounds, contracts, citizens' appeals, cases, chats, requests, news —
so that every page can be tried on realistic lists. It creates nothing in the database by itself: it signs in as the
people of the demo data and calls the cabinet's REST API, so each change passes the cabinet's own rules and leaves its
audit entries, history, notifications and search texts, exactly as if the people had done it by hand.

Node 24 or newer, no dependencies.

## Before the run

1. **The demo people.** Start the cabinet with `Seed:DemoData=true`, `Seed:DemoVolume=Full` and a `Seed:DemoPassword`
   (the `https` launch profile asks for the full volume; `docs/DEVELOPMENT.md`). The start creates three organizations
   (`ORG`, `FUND`, `NORD`) and some 135 accounts `…@odc.local` of every predefined role, among them the demo system
   administrator `sysadmin@odc.local`, whom the tool works as where an administrator is needed. Outside Development
   the start refuses `Seed:DemoData`: there the people are created by a one-off run of the operator's command
   `migrate` in the Development environment before the cabinet is started as usual. **Such a cabinet is for looking
   at, never for real work**: the demo accounts share one password that is no secret, and the first sign-in of an
   account enrols an authenticator with that password alone. Every start outside Development says so in a warning that
   counts them; a cabinet that is to be used for real starts from empty databases.
2. **Mail into a folder.** The demo addresses lead nowhere, and the cabinet writes a great deal of mail while it is
   filled: the notices of the first sign-ins, a letter to every holder of `tickets.manage` for each new request, the
   letters about API keys. Run the cabinet with `Email:PickupDirectory` (or without `Email:Host`) while the tool
   works and until the queue is empty, or a real mail provider returns every such letter to the sender — and the real
   people who administer the cabinet receive a letter for each of some hundred requests. The first part also turns the
   e-mails about notifications off for every demo account, so nothing goes to those addresses afterwards.

## Running

```bash
ODC_DEMO_PASSWORD="<Seed:DemoPassword>" node --use-system-ca tools/DemoData/seed.mjs \
  --url https://localhost:7180 --state src/ODC.Web/App_Data/demo-data.json
```

| Option | Meaning |
| --- | --- |
| `--url` | The cabinet's address. Its certificate must be trusted: `--use-system-ca` for one in the system's store (the development certificate after `dotnet dev-certs https --trust`), `NODE_EXTRA_CA_CERTS=<ca.pem>` for an authority of your own. The check is never turned off. |
| `--state` | The state file (below). One file per cabinet: the tool refuses a file of another address. |
| `--only a,b` | Run only these parts (those done before are skipped). |
| `--again a,b` | Run these parts although they are done. Catalogs are looked up first and made once; documents, messages and the like are made **in addition** to what is there. |
| `--scale 0.2` | Multiplies every volume; `1` is the full set below. Even a tiny scale makes one of every kind. |

The demo password comes from `ODC_DEMO_PASSWORD` and is never printed. A full run takes from twenty minutes to an hour, by the
machine: the tool keeps within the cabinet's limits (it waits as a 429 or 503 tells it to, and spreads the work over
many people), so it needs no setting changed and works against a cabinet configured as in production.

## The state file and signing in as a demo person

Two-factor sign-in is mandatory, so the first sign-in of every demo account connects an authenticator. The tool keeps
its key in the state file together with the list of finished parts — **keep that file out of the repository and do
not share it** (`App_Data/` is ignored by git). To sign in as a demo person in the browser, use the demo password and
the present code:

```bash
node tools/DemoData/code.mjs --state src/ODC.Web/App_Data/demo-data.json clerk@odc.local
```

It prints the code and the key, which can also be added to an authenticator app. Without an address it lists the
accounts. A lost state file means the demo accounts' authenticators are unknown: an administrator resets them on the
user cards, or the databases are created anew.

## What the parts make (scale 1)

The parts run in this order; a later one uses what an earlier one made.

| Part | What it makes |
| --- | --- |
| `accounts` | The first sign-in of everybody who can sign in (authenticator, profile photo); the e-mails about notifications turned off. |
| `structure` | Absences with substitutes (some from today, so substitutes act for heads of units), 15 signer groups, the organizations' ЄДРПОУ codes, individual permissions and phone numbers, four more roles and three unit types. |
| `catalogs` | The organizations' own document types with fields of every kind, number templates and default routes; letterheads; `.docx` templates; the packs `hr` and `education`; some 25 base routes (several with conditional stages) and 30 personal ones. |
| `documents` | About 470 documents by some 125 authors: drafts, documents waiting for approval or for a signature (also twenty at once for one person), approved, refused and corrected, withdrawn, archived and restored, annulled by agreement; annexes, links of every kind, tags, comments, views, moved deadlines, routes addressed to groups and positions, guests of another organization. Files: texts written in the editor, `.docx`, PDF and scans. |
| `registration` | 16 own journals and types numbered at registration; some 260 registrations: incoming letters with correspondents and their dates over the last year, outgoing answers, internal documents. |
| `resolutions` | Some 90 resolutions in trees up to four levels: fresh, in work, reported, returned, accepted, with the day moved, taken off control, cancelled. |
| `acquaintance` | 12 rounds for some 350 people, most of whom confirmed; three closed. |
| `contracts` | Some 120 counterparties (a part imported from a workbook, some inactive); about 90 contracts with their terms (active, ending within 7, 30 and 60 days, expired, completed, terminated), supplements, acts and protocols of disagreements. |
| `appeals` | Topics, the non-working days of the coming year, some 125 citizens' appeals and requests for public information in every state, with scans, executors and answers. |
| `casefiles` | A nomenclature of some 75 cases over several years, some 380 documents filed, closed cases, legal holds. |
| `chats` | 60 one-to-one and 25 group chats with some 3 500 messages, files and photos, reactions, edited, deleted, hidden and forwarded messages, people added and gone. |
| `tickets` | Some 110 requests to the support in every state, with conversations and handlers. |
| `news` | 28 articles (three drafts, two pinned) with images and galleries; some 750 comments in threads up to ten levels deep, reactions and views. |
| `profiles` | Colours of the interface for 60 people, English for 15, notifications read and deleted, five API keys and three webhooks. |

For the support, the news and the integrations a few demo people are given the individual permissions
`tickets.manage`, `news.manage`, `integrations.use` and `integrations.manage`, and three heads `documents.seal`.

## What it cannot make

- **Qualified signatures.** Nobody but a person with a real key can sign, so no document is `Signed`, nothing is
  imported with signatures or sealed, and no resolution or confirmation is signed. Documents whose route has a signer
  stay waiting for that person; whatever needs a completed document uses routes of approvals and acknowledgements.
- **The past.** The cabinet dates what happens at the moment it happens, and the tool does not move a clock.
  Everything is dated at the day of the run, except what a person enters as a date: a letter's own date, a contract's
  term, an absence, a deadline.
- **Destruction acts** before the retention of a closed case is over: a case closed now is kept at least until the
  end of the year, so a run after the new year (`--again casefiles`) is the first that can draw them up. That path of
  the tool has not run yet.
- **Past absences**, which the cabinet does not take, and **overdue ordinary appeals**, whose deadline counts from the
  registration.

## Layout

`seed.mjs` runs `parts/<name>.mjs` (each exports `run(world)`). `lib/world.mjs` is what they share: the people read
from the cabinet, cached sign-ins (`world.as(address)`, renewed in a long run), the second factor again where a change
asks for it (`world.withStepUp`), choices that are the same on every run, work a few at once. `lib/client.mjs` is the
HTTP client (cookies, the antiforgery token, waiting on 429 and 503), `lib/documents.mjs` drafts, sends and decides
documents for every part that needs them, `lib/files.mjs` makes pictures, `.docx` files and forms.
