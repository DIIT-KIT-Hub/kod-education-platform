import { screen, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import type { ParticipantRole } from "@/shared/api/schema";
import type { Schemas } from "@/test/factories";

/** The types of documents the tests know, by the word of the interface. */
export const typeIds = {
    order: "d0c70000-0000-7000-8000-000000000001",
    memo: "d0c70000-0000-7000-8000-000000000003",
    contract: "d0c70000-0000-7000-8000-000000000007",
    act: "d0c70000-0000-7000-8000-00000000000b",
} as const;

/**
 * An own field of a type: an optional line of text.
 * @param changes What differs.
 * @returns The field.
 */
export function makeField(changes: Partial<Schemas["DocumentFieldDefinitionDto"]> = {}): Schemas["DocumentFieldDefinitionDto"] {
    return {
        key: "partner",
        label: "Контрагент",
        kind: "Text",
        isRequired: false,
        maxLength: null,
        options: [],
        meaning: null,
        ...changes,
    };
}

/**
 * A type of documents as the authors see it.
 * @param id The identifier.
 * @param name The name.
 * @param changes What differs.
 * @returns The type.
 */
export function makeTypeOption(
    id: string,
    name: string,
    changes: Partial<Schemas["DocumentTypeOptionDto"]> = {},
): Schemas["DocumentTypeOptionDto"] {
    return {
        id,
        name,
        description: null,
        isActive: true,
        isContract: false,
        defaultRouteId: null,
        numberedAt: "OnCreation",
        fields: [],
        ...changes,
    };
}

/**
 * Four types without own fields.
 * @returns The types in their order.
 */
export function makeTypeOptions(): Schemas["DocumentTypeOptionDto"][] {
    return [
        makeTypeOption(typeIds.order, "Наказ"),
        makeTypeOption(typeIds.memo, "Службова записка"),
        makeTypeOption(typeIds.contract, "Договір"),
        makeTypeOption(typeIds.act, "Акт"),
    ];
}

/**
 * A type of documents as its administrator sees it: an own one that no document has.
 * @param changes What differs.
 * @returns The type.
 */
export function makeManagedType(changes: Partial<Schemas["DocumentTypeDto"]> = {}): Schemas["DocumentTypeDto"] {
    return {
        id: "type-1",
        code: "INVOICE",
        name: "Рахунок",
        description: "Рахунки постачальників",
        sortOrder: 200,
        isActive: true,
        isContract: false,
        requiresSignedResolutions: false,
        isBuiltIn: false,
        numberTemplate: "{yyyy}/{n}",
        hasOwnNumbers: false,
        numberedAt: "OnCreation",
        journalId: null,
        defaultRouteId: null,
        fields: [],
        letterhead: null,
        signs: null,
        defaultSigns: [],
        documentsCount: 0,
        canDelete: true,
        revision: "1",
        ...changes,
    };
}

/**
 * A value found in a file: a reliable number beside its label.
 * @param changes What differs.
 * @returns The value.
 */
export function makeCapturedValue(changes: Partial<Schemas["CapturedValueDto"]> = {}): Schemas["CapturedValueDto"] {
    return {
        field: "Number",
        value: "158/01-12",
        display: "158/01-12",
        counterpartyId: null,
        documentId: null,
        level: "Reliable",
        reasons: ["NextToLabel"],
        snippet: "Вих. № 158/01-12 від 03.12.2026",
        ...changes,
    };
}

/**
 * What was read from a file: its text, with nothing found in it.
 * @param changes What differs.
 * @returns The reading.
 */
export function makeCapture(changes: Partial<Schemas["CaptureDto"]> = {}): Schemas["CaptureDto"] {
    return { source: "FileText", state: "Read", isTruncated: false, types: [], values: [], ...changes };
}

/**
 * A letterhead no type uses: a general one with the name of the organization.
 * @param changes What differs.
 * @returns The letterhead.
 */
export function makeLetterhead(changes: Partial<Schemas["LetterheadDto"]> = {}): Schemas["LetterheadDto"] {
    return {
        id: "head-1",
        name: "Загальний бланк",
        kind: "General",
        layout: "Centered",
        isActive: true,
        higherBody: null,
        fullName: "Назва організації",
        shortName: null,
        usesDocumentUnit: false,
        unit: null,
        kindName: null,
        address: null,
        phone: null,
        email: null,
        website: null,
        typeNames: [],
        revision: "1",
        ...changes,
    };
}

/**
 * A registration journal: the built-in one of incoming documents.
 * @param changes What differs.
 * @returns The journal.
 */
export function makeJournal(changes: Partial<Schemas["RegistrationJournalDto"]> = {}): Schemas["RegistrationJournalDto"] {
    return {
        id: "j-in",
        code: "IN",
        name: "Вхідні документи",
        flow: "Incoming",
        indexTemplate: "ВХ-{yyyy}/{n}",
        sortOrder: 10,
        isActive: true,
        isBuiltIn: true,
        unitIds: [],
        canRead: true,
        canDelete: false,
        entryCount: 2,
        revision: "1",
        ...changes,
    };
}

/**
 * Presses a button of the question that is open.
 * @param user The simulated user.
 * @param button The button.
 */
export async function answerQuestion(user: UserEvent, button: string): Promise<void> {
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: button }));
}

/**
 * A person on a saved route.
 * @param id The identifier.
 * @param fullName The name.
 * @param canTakePart Whether they may take part now.
 * @param role What the route asks of them.
 * @returns The person.
 */
export function makeRouteMember(
    id: string,
    fullName: string,
    canTakePart = true,
    role: ParticipantRole = "Sign",
): Schemas["SavedRouteParticipantDto"] {
    return {
        id,
        fullName,
        email: `${id}@example.com`,
        position: "Директор",
        photoId: null,
        role,
        canTakePart,
        sourceKind: "Person",
        roleId: null,
    };
}

/**
 * Stages of one person each without deadlines: they act one after another.
 * @param people The people in order.
 * @returns The stages.
 */
export function inTurn<T>(...people: T[]): { participants: T[]; daysLimit: null; conditions: never[] }[] {
    return people.map((person) => ({ participants: [person], daysLimit: null, conditions: [] }));
}

/**
 * A saved route: the person's own, two signers one after another, with the signature by the type of the file.
 * @param changes What differs.
 * @returns The route.
 */
export function makeRoute(changes: Partial<Schemas["SavedRouteDto"]> = {}): Schemas["SavedRouteDto"] {
    return {
        id: "route-1",
        name: "Накази",
        isShared: false,
        signature: null,
        stages: inTurn(makeRouteMember("u-1", "Коваль Ірина Петрівна"), makeRouteMember("u-2", "Шевчук Петро")),
        canEdit: true,
        forTypeId: null,
        revision: "1",
        ...changes,
    };
}

/**
 * A condition of a stage: the own field «Сума» is above 100 000.
 * @param changes What differs.
 * @returns The condition.
 */
export function makeCondition(changes: Partial<Schemas["StageConditionDto"]> = {}): Schemas["StageConditionDto"] {
    return { field: "sum", label: "Сума", operator: "GreaterThan", values: ["100000"], names: [], ...changes };
}

/**
 * The route a multipart form carries.
 * @param form The form.
 * @returns The people of every stage, as `identifier role`; a position or a group by its source.
 */
export function routeOf(form: FormData): string[][] {
    const stages: string[][] = [];
    for (let stage = 0; form.has(`stages[${stage}].participants[0].role`); stage++) {
        const people: string[] = [];
        for (let place = 0; form.has(`stages[${stage}].participants[${place}].role`); place++) {
            const name = `stages[${stage}].participants[${place}]`;
            people.push([form.get(`${name}.userId`) ?? form.get(`${name}.sourceId`), form.get(`${name}.role`)].map(String).join(" "));
        }

        stages.push(people);
    }

    return stages;
}

/**
 * An annex of a document that waits for the person's signature.
 * @param id The annex.
 * @param changes What differs.
 * @returns The annex.
 */
export function makeAnnex(id: string, changes: Partial<Schemas["AnnexDto"]> = {}): Schemas["AnnexDto"] {
    return {
        id,
        registrationNumber: `2026/${id}`,
        title: `Наказ ${id}`,
        description: null,
        type: { id: typeIds.order, name: "Наказ" },
        file: {
            fileName: `${id}.pdf`,
            contentType: "application/pdf",
            size: 2048,
            sha256: "cd".repeat(32),
            isPdf: true,
            isTextTruncated: false,
        },
        fields: [],
        status: "InSigning",
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        signedCount: 0,
        signersCount: 2,
        canSign: true,
        canSeal: false,
        combinedSignatureId: null,
        canBeDeleted: true,
        isReceived: false,
        revision: null,
        ...changes,
    };
}

/**
 * A row of the register that waits for the person's signature.
 * @param id The document.
 * @param changes What differs.
 * @returns The row.
 */
export function makeAwaitingRow(id: string, changes: Partial<Schemas["DocumentListItemDto"]> = {}): Schemas["DocumentListItemDto"] {
    return {
        id,
        registrationNumber: `2026/${id}`,
        title: `Наказ ${id}`,
        type: { id: "type-order", name: "Наказ" },
        status: "InSigning",
        authorName: "Коваленко Марія Андріївна",
        unitName: "Відділ кадрів",
        createdAt: "2026-11-01T09:30:00Z",
        signedCount: 0,
        signersCount: 2,
        awaitedRole: "Sign",
        canAct: true,
        submittedAt: "2026-11-02T08:00:00Z",
        authorPhotoId: null,
        archivedFrom: null,
        dueAt: null,
        tags: [],
        annexCount: 0,
        packageId: null,
        snippet: null,
        origin: "Created",
        ...changes,
    };
}

/**
 * An open case of the nomenclature the person keeps, as the search of a case shows it.
 * @returns The case.
 */
export function makeCaseOption(): Schemas["CaseFileListItemDto"] {
    return {
        id: "case-7",
        year: 2026,
        index: "02-01",
        title: "Листування з установами",
        unitName: "Канцелярія",
        retentionKind: "Years",
        retentionYears: 5,
        state: "Open",
        documentCount: 1,
        retainUntil: null,
        isHeld: false,
        isInAct: false,
        canKeep: true,
    };
}
