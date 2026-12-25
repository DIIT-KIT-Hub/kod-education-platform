# Conditional stages of a base route (package `conditions`)

**Status: design only. No code of this package is written yet** — no server, client, tests, translations or manual section.
The code it builds on was read at `149193bd`; per-stage conditions need no refactoring of how routes keep their stages.

## The constraint found in the code

A stage is no entity: every step row carries `Stage`, `Order`, `DaysLimit`. So the conditions, and the places of skipped
stages, are kept beside the steps in one jsonb list. A sent document's step tables hold the resolved route only, so
visibility, admission, notifications and deadlines need no change.

## Domain (`Documents/Domain` of the module Documents)

- `StageConditionOperator`: `GreaterThan`, `GreaterOrEqual`, `LessThan`, `Equals`, `NotEquals`, `In`, `IsTrue`, `IsFalse`.
- `StageCondition(Field, Operator, Values, Label, Names)`: an own field by its key, or the built-in `$unit`, `$type`, `$amount`
  (own keys match `^[a-z][a-z0-9_]*$`, so they never collide). `Label` and `Names` are snapshots for display and are ignored
  when conditions are compared.
- Operators: number and `$amount`: >, >=, <, =, <> with one number; choice, `$unit` ("or below"), `$type`: `Equals`, `NotEquals`
  with one value, `In` with 1 to 50; flag: `IsTrue`, `IsFalse` without a value. At most 3 per stage, all must hold.
- `ConditionalStage(Stage, Conditions, Skipped?)`, `Stage` being the number on the unfolded route;
  `SkippedStage(Places, DaysLimit, Reasons)`, `SkippedPlace(UserId, Role, Kind?, SourceId?, RoleId?, Name?)` (`Name` only of a position or
  a group, never of a person), `SkipReason(Condition, Seen)`. Each needs a `ToString()` without personal data: `AuditChanges` records it.
- `RouteStage` gets an optional `Conditions`. `StageConditions` (neighbour of `RouteRules`): validate, evaluate, fold, unfold; stages without
  participants are left out before numbering, like in `RouteRules.Lay`.
- `Document.Conditions.cs`: `ApplyConditions(facts, moment)` unfolds the route, evaluates, folds, refuses when nobody is waited for, then goes
  through `ChangeRoute` and `Annul`. `Submit(moment)` keeps its signature and throws when there are conditional stages nobody decided.
- `SetRoute` sets the list after `ChangeRoute` (which keeps the sent version first). `Follow` copies the list and the decision to annexes;
  a package is judged by its main document. A person without an account may not stand on a conditional stage.
- A missing value is 400 naming the field; an unticked flag counts as false.
- Withdrawal and refusal leave the route folded; the editor gets it unfolded, and the next sending decides again.

## Schema (no migration written)

- `documents`, `document_sent_versions`, `saved_routes`: `conditional_stages jsonb not null default '[]'` with
  `ck_<table>_conditional_stages` `jsonb_typeof(conditional_stages) = 'array'` (`HasJsonList`).
- `saved_routes.for_type_id uuid null`, without a foreign key and with a column comment: `document_types.default_route_id` already points at
  saved routes, so a key would close a cycle.

## Services and contracts

- `RouteConditions` (scoped): checks a saved route's conditions against its type, the units and the types and fills the snapshots; checks that a
  document's conditions come from a shared route or stand on the document already; gathers the facts (`UnitHierarchy`, `ContractTerms`).
- Conditions only on shared routes; `ForTypeId` is required for an own field or `$amount` (a contract type only).
- Requests: `RouteStageInputDto.Conditions` (`Field`, `Operator`, `Values`), `SavedRouteRequestDto.ForTypeId` (last, with a default: the
  integration tests construct it). Answers: conditions on `SavedRouteStageDto`, `RouteStageEditDto`, `DocumentStageDto`; `ForTypeId` on
  `SavedRouteDto`; `SkippedStages` on `DocumentDetailsDto`. No new address. Guests are told of no condition and no skipped stage.
- Sending happens in `CreateDocumentHandler`, `UpdateDocumentHandler` and `ChangeDocumentStatusHandler` (its asynchronous check runs before the
  change: the place to gather facts and check the people of stages put back).
- Audit: the details of `DocumentSubmitted`, and of `DocumentCreated` when sent at once, name the skipped stages, rule and value.
- History: `DocumentHistoryEventType.StageSkipped = 40`, read from the document's last sending; earlier sendings stay in the audit trail only.

## Client

A pure evaluator mirroring the server, the «Умова» builder on the page of base routes, badges with the live state and «Завжди включати» in the
route field, the skipped stages in the confirmation of sending, muted on the card and in the history, names of `ConditionalStages` and
`ForTypeId` in `auditNames.ts`, the section «Умовні етапи» in the manual's topic about routes (uk, en).

## For the owner

- An amount in another currency than UAH cannot be compared: the design includes the stage.
- A person stands on a route once, so two alternative conditional stages cannot name the same person.
- To check: whether contract terms can be filled in before the first save; otherwise "create and send at once" with a rule on the amount always
  answers 400.

## Left to do

Everything: server, server tests, client, client tests, manual, `en/conditions.json`, `locales/pending/conditions.json`.
