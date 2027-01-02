import { mockApi } from "@/test/server";
import { makeUserRef, type Schemas } from "@/test/factories";

/** The deal of the tests. */
export const dealId = "deal-1";

/** A person of another organization. */
export const guest = makeUserRef({ id: "guest-1", fullName: "Бондар Олег Петрович" });

/**
 * A deal of the register.
 * @param changes Changed fields.
 * @returns The row.
 */
export function makeDealRow(changes: Partial<Schemas["DealRoomListItemDto"]> = {}): Schemas["DealRoomListItemDto"] {
    return {
        id: dealId,
        name: "Постачання обладнання",
        state: "Open",
        myRole: "Lead",
        memberCount: 3,
        counterparties: ["ТОВ «Обрій»"],
        createdAt: "2026-12-01T09:00:00Z",
        activeAt: "2026-12-20T09:00:00Z",
        ...changes,
    };
}

/**
 * An open deal as its lead sees it.
 * @param changes Changed fields.
 * @returns The deal.
 */
export function makeDeal(changes: Partial<Schemas["DealRoomDto"]> = {}): Schemas["DealRoomDto"] {
    return {
        id: dealId,
        name: "Постачання обладнання",
        description: "Договір, специфікація та акти",
        state: "Open",
        unitName: "Відділ закупівель",
        createdBy: makeUserRef(),
        createdAt: "2026-12-01T09:00:00Z",
        closedAt: null,
        counterparties: [{ id: "cp-1", name: "ТОВ «Обрій»" }],
        chatId: "chat-1",
        myRole: "Lead",
        joinedAt: "2026-12-01T09:00:00Z",
        canLead: true,
        isGuest: false,
        revision: "r1",
        ...changes,
    };
}

/**
 * A draft in the deal, which its members do not see yet.
 * @param changes Changed fields.
 * @returns The document.
 */
export function makeDealDocument(changes: Partial<Schemas["DealRoomDocumentDto"]> = {}): Schemas["DealRoomDocumentDto"] {
    return {
        documentId: "doc-1",
        registrationNumber: "2026/000001",
        title: "Договір постачання",
        type: { id: "type-1", name: "Договір" },
        status: "Draft",
        annexCount: 0,
        submittedAt: null,
        awaitedRole: null,
        addedBy: makeUserRef(),
        addedAt: "2026-12-02T09:00:00Z",
        position: 1,
        showsDraft: false,
        canShowDraft: true,
        canRemove: true,
        ...changes,
    };
}

/**
 * A file that waits for the lead's decision.
 * @param changes Changed fields.
 * @returns The file.
 */
export function makeOffer(changes: Partial<Schemas["DealRoomOfferDto"]> = {}): Schemas["DealRoomOfferDto"] {
    return {
        id: "offer-1",
        fileName: "Специфікація.pdf",
        size: 2048,
        state: "Pending",
        submittedBy: guest,
        submittedAt: "2026-12-10T09:00:00Z",
        expiresAt: "2027-01-09T09:00:00Z",
        decidedBy: null,
        decidedAt: null,
        reason: null,
        documentId: null,
        canDownload: true,
        canDecline: true,
        canAccept: true,
        ...changes,
    };
}

/**
 * A person of the deal.
 * @param changes Changed fields.
 * @returns The member.
 */
export function makeDealMember(changes: Partial<Schemas["DealRoomMemberDto"]> = {}): Schemas["DealRoomMemberDto"] {
    return {
        user: makeUserRef(),
        position: "Юрист, Відділ закупівель",
        isGuest: false,
        role: "Member",
        joinedAt: "2026-12-01T09:00:00Z",
        admittedBy: makeUserRef(),
        ...changes,
    };
}

/**
 * Something that happened in the deal.
 * @param changes Changed fields.
 * @returns The line.
 */
export function makeEvent(changes: Partial<Schemas["DealRoomTimelineItemDto"]> = {}): Schemas["DealRoomTimelineItemDto"] {
    return {
        moment: "2026-12-01T09:00:00Z",
        kind: "Created",
        documentEvent: null,
        actor: makeUserRef(),
        onBehalfOf: null,
        person: null,
        documentId: null,
        registrationNumber: null,
        title: null,
        fileName: null,
        ...changes,
    };
}

/**
 * What the page of a deal reads.
 */
export interface DealAnswers {
    /** The deal. */
    readonly deal?: Schemas["DealRoomDto"];
    /** Its documents. */
    readonly documents?: Schemas["DealRoomDocumentDto"][];
    /** How many documents the person does not see. */
    readonly hiddenCount?: number;
    /** Its offered files. */
    readonly offers?: Schemas["DealRoomOfferDto"][];
    /** Whether the person may offer a file. */
    readonly canOffer?: boolean;
    /** Its people. */
    readonly members?: Schemas["DealRoomMemberDto"][];
}

/**
 * Answers everything the page of a deal reads.
 * @param answers What differs from an open deal without documents and files.
 */
export function mockDeal({
    deal = makeDeal(),
    documents = [],
    hiddenCount = 0,
    offers = [],
    canOffer = true,
    members = [makeDealMember()],
}: DealAnswers = {}): void {
    mockApi("get", "/api/v1/deal-rooms/{id}", deal);
    mockApi("get", "/api/v1/deal-rooms/{id}/documents", { items: documents, hiddenCount });
    mockApi("get", "/api/v1/deal-rooms/{id}/offers", { items: offers, canOffer });
    mockApi("get", "/api/v1/deal-rooms/{id}/members", members);
}
