import type { ParticipantRole } from "@/shared/api/schema";
import type { Schemas } from "@/test/factories";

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
    return { id, fullName, email: `${id}@example.com`, position: "Директор", photoId: null, role, canTakePart };
}

/**
 * Stages of one person each without deadlines: they act one after another.
 * @param people The people in order.
 * @returns The stages.
 */
export function inTurn<T>(...people: T[]): { participants: T[]; daysLimit: null }[] {
    return people.map((person) => ({ participants: [person], daysLimit: null }));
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
        ...changes,
    };
}

/**
 * The route a multipart form carries.
 * @param form The form.
 * @returns The people of every stage, as `identifier role`.
 */
export function routeOf(form: FormData): string[][] {
    const stages: string[][] = [];
    for (let stage = 0; form.has(`stages[${stage}].participants[0].userId`); stage++) {
        const people: string[] = [];
        for (let place = 0; form.has(`stages[${stage}].participants[${place}].userId`); place++) {
            const name = `stages[${stage}].participants[${place}]`;
            people.push([form.get(`${name}.userId`), form.get(`${name}.role`)].map(String).join(" "));
        }

        stages.push(people);
    }

    return stages;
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
        kind: "Order",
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
        ...changes,
    };
}
