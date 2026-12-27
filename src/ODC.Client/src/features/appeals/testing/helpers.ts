import type { UserLookupItemDto } from "@/shared/api/schema";
import { makeUserRef, type Schemas } from "@/test/factories";

/** The units the person works with. */
export const appealUnits: Schemas["UnitOptionDto"][] = [
    { id: "unit-1", name: "Канцелярія", code: "A-01", isOrganization: false, depth: 0 },
    { id: "unit-2", name: "Відділ благоустрою", code: "A-02", isOrganization: false, depth: 0 },
];

/**
 * A person the search of executors finds.
 * @returns The person.
 */
export function makeExecutor(): UserLookupItemDto {
    return { id: "user-7", fullName: "Мельник Олег Іванович", email: "oleg@example.com", position: "Інженер", photoId: null };
}

/**
 * What the forms offer to a registrar.
 * @param changes Changed fields.
 * @returns The options.
 */
export function makeAppealOptions(changes: Partial<Schemas["AppealOptionsDto"]> = {}): Schemas["AppealOptionsDto"] {
    return {
        canManage: true,
        canReport: true,
        registrationUnits: appealUnits,
        responsibleUnits: appealUnits,
        units: appealUnits,
        topics: [
            { id: "topic-1", name: "Благоустрій", sortOrder: 10, isActive: true },
            { id: "topic-2", name: "Стара тема", sortOrder: 20, isActive: false },
        ],
        ...changes,
    };
}

/**
 * An appeal of the register.
 * @param changes Changed fields.
 * @returns The row.
 */
export function makeAppealRow(changes: Partial<Schemas["AppealListItemDto"]> = {}): Schemas["AppealListItemDto"] {
    return {
        id: "appeal-1",
        index: "ЗА-2026/5",
        registeredOn: "2026-12-10",
        kind: "Statement",
        subject: "Ремонт тротуару",
        applicantName: "Заявник Перший",
        isAnonymous: false,
        isErased: false,
        isApplicantHidden: false,
        topic: { id: "topic-1", name: "Благоустрій" },
        responsibleUnit: { id: "unit-2", name: "Відділ благоустрою" },
        executor: null,
        dueOn: "2027-01-10",
        dueAt: "2027-01-10T21:59:59Z",
        isOpen: true,
        isOverdue: false,
        state: "Registered",
        outcome: null,
        isControlled: false,
        ...changes,
    };
}

/** What a reader who changes nothing may do with an appeal. */
export const noAppealRights: Schemas["AppealRightsDto"] = {
    canAssign: false,
    extendUntil: null,
    extensionNoticeBy: null,
    shortenUntil: null,
    returnImproperBy: null,
    returnIncompleteBy: null,
    canSetAside: false,
    redirectBy: null,
    canAnswer: false,
    canClose: false,
    canReopen: false,
    canLinkFiles: false,
    canErase: false,
};

/**
 * An appeal in work as whoever manages it sees it.
 * @param changes Changed fields.
 * @returns The card.
 */
export function makeAppeal(changes: Partial<Schemas["AppealDto"]> = {}): Schemas["AppealDto"] {
    return {
        id: "appeal-1",
        index: "ЗА-2026/5",
        registeredOn: "2026-12-10",
        registeredBy: makeUserRef(),
        kind: "Statement",
        way: "Post",
        forwardedBy: null,
        forwardedNumber: null,
        receivedOn: "2026-12-09",
        receivedAt: null,
        isCollective: false,
        isRepeated: false,
        isAnonymous: false,
        isSimple: false,
        isUrgent: false,
        isControlled: false,
        subject: "Ремонт тротуару",
        topic: { id: "topic-1", name: "Благоустрій" },
        registrationUnit: { id: "unit-1", name: "Канцелярія" },
        responsibleUnit: { id: "unit-2", name: "Відділ благоустрою" },
        executor: null,
        applicant: { name: "Заявник Перший", address: "Київ", phone: null, email: null, socialCategory: null },
        summary: "Просить полагодити тротуар.",
        isApplicantHidden: false,
        state: "Registered",
        outcome: null,
        dueOn: "2027-01-10",
        dueAt: "2027-01-10T21:59:59Z",
        lastWorkingDay: "2027-01-08",
        isOverdue: false,
        informedOn: null,
        extensionGround: null,
        extensionDecidedBy: null,
        return: null,
        setAside: null,
        previousAppeal: null,
        redirectedTo: null,
        redirectedOn: null,
        redirectInformedOn: null,
        finishBy: null,
        answeredOn: null,
        isInTime: null,
        closedAt: null,
        erasedAt: null,
        answer: null,
        files: [],
        timeline: [{ id: "action-1", kind: "Registered", actor: makeUserRef(), at: "2026-12-10T08:00:00Z", note: null, day: null }],
        revision: 3,
        rights: {
            ...noAppealRights,
            canAssign: true,
            extendUntil: "2027-01-24",
            shortenUntil: "2027-01-09",
            returnImproperBy: "2026-12-19",
            returnIncompleteBy: "2026-12-14",
            canSetAside: true,
            redirectBy: "2026-12-14",
            canAnswer: true,
            canClose: true,
            canLinkFiles: true,
        },
        ...changes,
    };
}

/**
 * A document of an appeal.
 * @param changes Changed fields.
 * @returns The document.
 */
export function makeAppealDocument(changes: Partial<Schemas["AppealDocumentDto"]> = {}): Schemas["AppealDocumentDto"] {
    return {
        id: "document-1",
        number: "2026/000012",
        title: "Відповідь заявнику",
        status: "InSigning",
        completedAt: null,
        canOpen: true,
        ...changes,
    };
}
