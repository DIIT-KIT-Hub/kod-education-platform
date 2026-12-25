# Conditional stages of a base route (package `conditions`)

**Status: written, never built or run.** Server, server tests, client, client tests, manual (uk, en) and translations are on the
branch; no compiler, analyzer, test or browser has seen them. Base: `149193bd`.

## What was built

A stage of a base (shared) saved route may have up to 3 conditions, all of which must hold. They are judged once, when the
document is sent; a stage that does not meet them is left out, and the document keeps what was skipped and why.

- `StageConditionOperator`: `GreaterThan`, `GreaterOrEqual`, `LessThan`, `Equal`, `NotEqual`, `In`, `IsTrue`, `IsFalse`.
- What a condition asks of: `$unit` (the unit or any above it), `$type`, `$amount` (contracts only, in UAH), or an own field of the
  route's type: number, choice, flag. Texts and dates are not compared. `In` takes 1 to 50 values.
- An own field or `$amount` needs the route's type (`ForTypeId`).
- A flag nobody ticked is false. An empty number or choice, or a field the document's type lacks, refuses the sending (400) and names
  the field. **An amount that is not known (no contract card, no amount, another currency, not a contract) keeps the stage on the
  route.**
- A route on which nobody is waited for after the skipping is refused.
- A document has no conditions of its own: they must match a stage of a shared route or stand on the document already. The author
  may only take one away («Завжди включати»).
- After a refusal or a withdrawal the editor gets the whole route again, and the next sending judges anew.
- Annexes follow the main document's decision. A person without an account may not stand on a conditional stage.
- Guests are told of no condition and no skipped stage, neither on the card nor in the history.

Client: the builder on the page of a base route with the type of the route; the rule with a live preview («Етап буде в
маршруті», «Етап буде пропущено», «Залежить від даних документа») in the form of a document; a question before sending that names
the stages to be skipped; the rules, the skipped stages and their reasons on the card; `StageSkipped` in the history. The preview is
computed in the browser (`lib/stageConditions.ts`); the server alone decides. From the card, which does not hold all the data, the
question names the rules without a verdict.

## Schema for the migration (organization database)

- `documents`, `document_sent_versions`, `saved_routes`: `conditional_stages jsonb NOT NULL`; existing rows need `'[]'`. Check
  `ck_<table>_conditional_stages`: `jsonb_typeof(conditional_stages) = 'array'`.
- `saved_routes.for_type_id uuid NULL`, no foreign key, column comment "The type of documents the route is written for; no foreign
  key: document_types.default_route_id points here already."

The master database does not change.

## API

No new address, setting or audit action.

- Requests: `RouteStageInputDto.conditions` (`StageConditionInputDto`: `field`, `operator`, `values`); `SavedRouteRequestDto.forTypeId`.
- Answers: `conditions` (`StageConditionDto`: `field`, `label`, `operator`, `values`, `names`) on `SavedRouteStageDto`,
  `RouteStageEditDto`, `DocumentStageDto`; `SavedRouteDto.forTypeId`; `DocumentDetailsDto.skippedStages` (`SkippedStageDto`,
  `SkippedPlaceDto`, `SkipReasonDto`).
- `DocumentHistoryEventType.StageSkipped = 40`: `signaturesCount` is the number of the stage on the whole route, `note` the reason.
- New error code: `route_condition_unknown` (400). The other refusals are ordinary validation errors.
- Audit: the details of `documents.created` and `documents.submitted` name the skipped stages; the recorded fields
  `ConditionalStages` and `ForTypeId` are named in `auditNames.ts`.

## To do when merging

- Write the migration and its pins, regenerate `schema.d.ts` and `docs/API.md`, extract the texts and fill them from
  `src/ODC.Client/src/locales/pending/conditions.json` (an array of `uk`, `en` and an optional `context`; texts the catalogue has
  already are left out). Server texts are in `en/conditions.json`.
- Root `CLAUDE.md`, "Saved routes" and "The route": conditions only on shared routes, judged at sending, an unknown amount keeps the
  stage, `conditional_stages` beside the steps, the step tables hold only the resolved route. `docs/CLIENT.md`, "Маршрут документа": the
  conditions of a stage and the preview.

## Limits and risks

- A person stands on a route once, so two alternative conditional stages cannot name the same person.
- The history tells the skips of the last sending only; the earlier ones are in the audit trail.
- When a base route's condition changes, a draft keeps and may send its own; applying a copy read before the change is refused with
  `route_condition_unknown` until the page is read again.
- Deleting a type a route is written for is not blocked: `for_type_id` then points at nothing and the next save of the route is refused.
- Packs of documents create routes without conditions.
- The name of a built-in type in a kept reason is not translated.
- The builder offers the units its keeper may write documents in; the others already in a condition keep their names.
- An author who is not offered the head of the unit tree sees «Залежить від даних документа» for some rules about units.
- A document created and sent by one API request has no contract terms yet, so a rule on the amount keeps the stage. The client saves the
  terms before it sends.

## For the owner

- An unknown amount or one in another currency includes the stage (decided by the coordinator, to be confirmed).
- Should deleting a type be blocked while a base route is written for it?
- Should amounts in other currencies be compared, and at which rate?

## Left out

Conditions on dates and texts, "any of" between conditions, conditions on routes of one's own, conditions in packs.
