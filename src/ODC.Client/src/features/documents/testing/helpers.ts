import type { Schemas } from "@/test/factories";

/**
 * A person on a saved route.
 * @param id The identifier.
 * @param fullName The name.
 * @param canSign Whether they may sign now.
 * @returns The person.
 */
export function makeRouteSigner(id: string, fullName: string, canSign = true): Schemas["SavedRouteSignerDto"] {
    return { id, fullName, email: `${id}@example.com`, position: "Директор", photoId: null, canSign };
}

/**
 * A saved route: the person's own, sequential, with the signature by the type of the file.
 * @param changes What differs.
 * @returns The route.
 */
export function makeRoute(changes: Partial<Schemas["SavedRouteDto"]> = {}): Schemas["SavedRouteDto"] {
    return {
        id: "route-1",
        name: "Накази",
        isShared: false,
        signingMode: "Sequential",
        signature: null,
        signers: [makeRouteSigner("u-1", "Коваль Ірина Петрівна"), makeRouteSigner("u-2", "Шевчук Петро")],
        canEdit: true,
        ...changes,
    };
}
