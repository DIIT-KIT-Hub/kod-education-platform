import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { CorrespondenceWay, DocumentFlow, RegistrationDetailsDto, RegistrationFactsRequestDto } from "@/shared/api/schema";
import { correspondenceWayNames, documentFlowNames } from "@/shared/i18n/display";
import { numberOf, templateProblem, templateTokens, type NumberExample } from "./documentTypes";

/** The longest values of a registration (match DocumentRegistration). */
export const maxCorrespondentLength = 300;
export const maxCorrespondentNumberLength = 100;
export const maxSummaryLength = 1000;

/** The most sheets or annexes the journal writes (matches DocumentRegistration.MaxCount). */
const maxCount = 100_000;

/** The longest index: a document's number, less the suffix of its last annex (matches NumberTemplates.FitsWithAnnexes). */
const maxIndexLength = 29;

/** The digits the counter of a journal may take in time (matches NumberTemplates). */
const longestCounter = 7;

/** The template a journal gets when it is given none (matches NumberTemplates.DefaultOfJournal). */
export const defaultJournalTemplate = "{j}-{yyyy}/{n}";

/** The mark of the journal's code. */
const journalToken = "{j}";

/** The marks of a journal's template, each with what stands in its place. */
export const journalTemplateTokens = [...templateTokens, { token: journalToken, meaning: msg`код журналу` }] as const;

/** The kinds of journals in the order of the lists. */
export const documentFlows = Object.keys(documentFlowNames) as DocumentFlow[];

/** The ways of a correspondence in the order of the lists. */
export const correspondenceWays = Object.keys(correspondenceWayNames) as CorrespondenceWay[];

/**
 * An index as a template of a journal makes it.
 * @param template The template, "" for the default one.
 * @param code The code of the journal.
 * @param example What the number is made for.
 * @returns The index.
 */
export function indexOf(template: string, code: string, example: NumberExample): string {
    return numberOf((template.trim() || defaultJournalTemplate).replaceAll(journalToken, code), example);
}

/**
 * What is wrong with the template of a journal (the server checks the same).
 * @param template The template, "" for the default one.
 * @param code The code of the journal.
 * @param example What the number is made for.
 * @returns The message, or null.
 */
export function journalTemplateProblem(template: string, code: string, example: NumberExample): MessageDescriptor | null {
    const text = (template.trim() || defaultJournalTemplate).replaceAll(journalToken, code);
    const problem = templateProblem(text, true, example);
    if (problem) {
        return problem;
    }

    return numberOf(text, example, "0".repeat(longestCounter)).length > maxIndexLength
        ? msg`Індекс за цим шаблоном буде довшим за ${maxIndexLength} символів. Скоротіть шаблон.`
        : null;
}

/**
 * What a registrar writes of a document, as a form holds it.
 */
export interface FactsDraft {
    /** The correspondent of the directory, or null for one written by hand. */
    readonly correspondentId: string | null;
    readonly correspondentName: string;
    readonly correspondentNumber: string;
    /** The day (`yyyy-MM-dd`), or "". */
    readonly correspondentDate: string;
    readonly way: CorrespondenceWay | "";
    readonly summary: string;
    readonly sheetCount: string;
    readonly annexCount: string;
}

/** The facts of a document nothing was written of yet. */
export const noFacts: FactsDraft = {
    correspondentId: null,
    correspondentName: "",
    correspondentNumber: "",
    correspondentDate: "",
    way: "",
    summary: "",
    sheetCount: "",
    annexCount: "",
};

/**
 * The facts the journal holds, for the form that changes them.
 * @param registration The line of the journal.
 * @returns The draft.
 */
export function factsOf(registration: RegistrationDetailsDto): FactsDraft {
    return {
        correspondentId: registration.correspondentId ?? null,
        correspondentName: registration.correspondentName ?? "",
        correspondentNumber: registration.correspondentNumber ?? "",
        correspondentDate: registration.correspondentDate ?? "",
        way: registration.way ?? "",
        summary: registration.summary ?? "",
        sheetCount: registration.sheetCount?.toString() ?? "",
        annexCount: registration.annexCount?.toString() ?? "",
    };
}

/**
 * What is wrong with the facts, by the field.
 */
export type FactsProblems = Partial<Record<keyof FactsDraft, MessageDescriptor>>;

/**
 * Checks the facts (the server checks the same).
 * @param facts The facts.
 * @param flow The flow of the document: an incoming one names its correspondent.
 * @returns What is wrong; empty when nothing is.
 */
export function factsProblems(facts: FactsDraft, flow: DocumentFlow): FactsProblems {
    return {
        ...(flow === "Incoming" &&
            facts.correspondentName.trim() === "" && { correspondentName: msg`Вкажіть, від кого надійшов документ.` }),
        ...(!isCount(facts.sheetCount) && { sheetCount: msg`Вкажіть ціле число від 0 до 100 000.` }),
        ...(!isCount(facts.annexCount) && { annexCount: msg`Вкажіть ціле число від 0 до 100 000.` }),
    };
}

/**
 * The facts as the server takes them; an internal document has no correspondent.
 * @param facts The checked facts.
 * @param flow The flow of the document.
 * @returns The request.
 */
export function factsToSend(facts: FactsDraft, flow: DocumentFlow): RegistrationFactsRequestDto {
    const outside = flow !== "Internal";
    const name = facts.correspondentName.trim();
    return {
        correspondentId: outside ? facts.correspondentId : null,
        correspondentName: outside && facts.correspondentId === null && name !== "" ? name : null,
        correspondentNumber: outside ? facts.correspondentNumber.trim() || null : null,
        correspondentDate: outside ? facts.correspondentDate || null : null,
        way: outside ? facts.way || null : null,
        summary: facts.summary.trim() || null,
        sheetCount: countOf(facts.sheetCount),
        annexCount: countOf(facts.annexCount),
    };
}

/**
 * Whether a text is a count or nothing.
 * @param text What was typed.
 * @returns The answer.
 */
function isCount(text: string): boolean {
    const count = countOf(text);
    return count === null || (Number.isInteger(count) && count >= 0 && count <= maxCount);
}

/**
 * Reads a count.
 * @param text What was typed.
 * @returns The number, or null for nothing.
 */
function countOf(text: string): number | null {
    return text.trim() === "" ? null : Number(text);
}
