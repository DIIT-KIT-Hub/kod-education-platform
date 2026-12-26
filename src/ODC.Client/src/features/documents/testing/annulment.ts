import type { Schemas } from "@/test/factories";

/**
 * A person of a finished route: signed the document unless told otherwise.
 * @param changes What differs.
 * @returns The participant.
 */
export function makeParty(changes: Partial<Schemas["DocumentParticipantDto"]> = {}): Schemas["DocumentParticipantDto"] {
    return {
        userId: "user-2",
        fullName: "Коваленко Марія Андріївна",
        position: "Директорка",
        role: "Sign",
        status: "Signed",
        decidedAt: "2026-11-03T10:00:00Z",
        comment: null,
        photoId: null,
        waitingSince: null,
        actedBy: null,
        addressId: null,
        addressName: null,
        external: null,
        ...changes,
    };
}

/**
 * A party of an annulment as the server names it: signed the document unless told otherwise.
 * @param changes What differs.
 * @returns The party.
 */
export function makeAnnulmentParty(changes: Partial<Schemas["AnnulmentPartyDto"]> = {}): Schemas["AnnulmentPartyDto"] {
    return { id: "user-2", fullName: "Коваленко Марія Андріївна", position: "Директорка", role: "Sign", photoId: null, ...changes };
}

/**
 * A finished route of one stage.
 * @param participants Its people.
 * @returns The stages.
 */
export function makeFinishedRoute(...participants: Schemas["DocumentParticipantDto"][]): Schemas["DocumentStageDto"][] {
    return [{ number: 1, isCurrent: false, participants, daysLimit: null, dueAt: null, addressees: [], conditions: [] }];
}

/**
 * An annulment one of three parties has agreed to.
 * @param changes What differs.
 * @returns The annulment.
 */
export function makeAnnulment(
    changes: Partial<NonNullable<Schemas["DocumentDetailsDto"]["annulment"]>> = {},
): NonNullable<Schemas["DocumentDetailsDto"]["annulment"]> {
    return {
        annulledAt: null,
        actId: "act-1",
        actNumber: "2026/0009",
        reason: "Роботи не виконуватимуть",
        startedAt: "2026-11-19T10:00:00Z",
        agreed: 1,
        parties: 3,
        ...changes,
    };
}
