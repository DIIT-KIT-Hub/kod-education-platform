import type { AwaitedAcquaintanceDto, DocumentListItemDto, ParticipantRole } from "@/shared/api/schema";

/** How many documents are signed or decided on at once at most. */
export const maxSelected = 50;

/**
 * What a document may ask of a person in the list: a signature, an approval or an acknowledgement. The seal of the
 * organization is put on the document's card, one document at a time.
 */
export type AskedRole = Exclude<ParticipantRole, "Inform" | "Seal">;

/**
 * What the route of a document lets the person do now.
 * @param item The row of the register.
 * @returns The role they act in, or null when the route asks nothing they may do.
 */
function askedByRoute(item: DocumentListItemDto): AskedRole | null {
    const role = item.awaitedRole;
    return item.canAct && role && role !== "Inform" && role !== "Seal" ? role : null;
}

/**
 * The round of acquaintance that asks the person to acknowledge a completed document, when it can be done from the list: an
 * acknowledgement that is signed is made on the document's card.
 * @param item The row of the register.
 * @returns The round, or null when the route asks or nothing does.
 */
export function askingRound(item: DocumentListItemDto): AwaitedAcquaintanceDto | null {
    return askedByRoute(item) === null && item.acquaintance && !item.acquaintance.requiresSignature ? item.acquaintance : null;
}

/**
 * What a document lets the person do now, by its route or by a round of acquaintance.
 * @param item The row of the register.
 * @returns The role they act in, or null when they may do nothing.
 */
export function askedOf(item: DocumentListItemDto): AskedRole | null {
    return askedByRoute(item) ?? (askingRound(item) ? "Acknowledge" : null);
}

/**
 * What every one of the documents asks of the person.
 * @param items The documents.
 * @returns The role, or null when they ask different things (or there are none).
 */
export function commonRole(items: readonly DocumentListItemDto[]): AskedRole | null {
    const [first] = items;
    const role = first ? askedOf(first) : null;
    return items.every((item) => askedOf(item) === role) ? role : null;
}

/**
 * Leaves out the chosen documents whose row shows something else now: they were done, sent again or ask another thing. A
 * document of another page is kept: the server decides on it.
 * @param selected The chosen documents.
 * @param rows The rows on the screen.
 * @returns The documents still chosen.
 */
export function stillChosen(
    selected: readonly DocumentListItemDto[],
    rows: readonly DocumentListItemDto[],
): readonly DocumentListItemDto[] {
    return selected.filter((item) => {
        const row = rows.find((other) => other.id === item.id);
        return (
            !row ||
            (askedOf(row) === askedOf(item) &&
                row.submittedAt === item.submittedAt &&
                askingRound(row)?.roundId === askingRound(item)?.roundId)
        );
    });
}

/**
 * Adds documents to the chosen ones, up to {@link maxSelected}.
 * @param selected The chosen documents.
 * @param items The documents to add (those that let the person do nothing are left out).
 * @returns The chosen documents.
 */
export function withItems(selected: readonly DocumentListItemDto[], items: readonly DocumentListItemDto[]): readonly DocumentListItemDto[] {
    const known = new Set(selected.map((item) => item.id));
    return [...selected, ...items.filter((item) => !known.has(item.id) && askedOf(item) !== null)].slice(0, maxSelected);
}

/**
 * Takes documents off the chosen ones.
 * @param selected The chosen documents.
 * @param ids The documents to take off.
 * @returns The rest.
 */
export function withoutItems(selected: readonly DocumentListItemDto[], ids: readonly string[]): readonly DocumentListItemDto[] {
    return selected.filter((item) => !ids.includes(item.id));
}
