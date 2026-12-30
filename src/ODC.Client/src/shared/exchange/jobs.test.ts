import { describe, expect, it } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import { makeImport, makeJob, makeOutcome } from "@/test/jobs";
import { importProgress, isApplying, isUnderWay, progressOf, subjectOf } from "./jobs";

/** A problem of a file. */
const problem = { row: 4, subject: "ivan@odc.local", message: "Невідома роль «boss»." };

describe("subjectOf", () => {
    it.each([
        ["documents.register", "Документи", "/documents"],
        ["documents.journal", "Журнал реєстрації", "/documents/journals"],
        ["documents.resolutions", "Доручення", "/documents/resolutions"],
        ["documents.seals", "Журнал печатки", "/documents/seal-uses"],
        ["documents.contracts", "Договори", "/contracts"],
        ["documents.counterparties", "Контрагенти", "/counterparties"],
        ["documents.acquaintance", "Лист ознайомлення", undefined],
        ["documents.acquaintance-sheet", "Лист ознайомлення", undefined],
        ["documents.signature-sheet", "Аркуш підписів", undefined],
        ["documents.verification-protocol", "Протокол перевірки", undefined],
        ["documents.case-archive", "Архівний пакет справи", "/case-files"],
        ["documents.appeals", "Звіт про звернення громадян", "/appeals/report"],
        ["people.users", "Користувачі", "/admin/users"],
    ])("names %s and knows its page", (kind, name, page) => {
        expect(i18n._(subjectOf(kind).name)).toBe(name);
        expect(subjectOf(kind).page?.to).toBe(page);
    });

    it.each(["documents.something-new", "constructor"])("has a name for a kind it does not know: %s", (kind) => {
        expect(i18n._(subjectOf(kind).name)).toBe("Дані кабінету");
        expect(subjectOf(kind).page).toBeUndefined();
    });
});

describe("the state of a job", () => {
    it("is under way while it waits for its turn or runs", () => {
        expect(["Queued", "Running"].every((state) => isUnderWay({ state: state as "Queued" }))).toBe(true);
        expect(isUnderWay({ state: "AwaitingConfirmation" })).toBe(false);
        expect(isUnderWay({ state: "Succeeded" })).toBe(false);
    });

    it("tells the check of a file from the import itself by the report", () => {
        expect(isApplying(makeImport({ state: "Running", report: null }))).toBe(false);
        expect(isApplying(makeImport({ state: "Running" }))).toBe(true);
        expect(isApplying(makeImport())).toBe(false);
    });
});

describe("the steps", () => {
    it.each([
        ["before a file", null, 0],
        ["while the file is checked", makeImport({ state: "Queued", report: null }), 1],
        ["with errors to correct", makeImport({ canConfirm: false, report: makeOutcome({ problems: [problem] }) }), 1],
        ["before the confirmation", makeImport(), 2],
        ["while the rows are saved", makeImport({ state: "Running" }), 3],
        ["after the import", makeImport({ state: "Succeeded", report: makeOutcome({ applied: true }) }), 4],
    ])("of an import: %s", (_when, job, current) => {
        expect(importProgress(job).current).toBe(current);
        expect(importProgress(job).steps).toHaveLength(4);
    });

    it("of an export end with the file", () => {
        expect(progressOf(makeJob({ state: "Running" }))?.current).toBe(1);
        expect(progressOf(makeJob())?.current).toBe(3);
    });

    it.each(["Failed", "Cancelled", "Expired"] as const)("are not shown for a job without its result: %s", (state) => {
        expect(progressOf(makeJob({ state }))).toBeNull();
        expect(progressOf(makeImport({ state }))).toBeNull();
    });
});
