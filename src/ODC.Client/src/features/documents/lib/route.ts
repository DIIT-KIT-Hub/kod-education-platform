import type { ParticipantRole, RouteStageEditDto, RouteStageInputDto, UserLookupItemDto } from "@/shared/api/schema";

/** The most people on a route (matches Document.MaxSigners). */
export const maxParticipants = 50;

/**
 * A person of a route in a form.
 */
export interface RouteMember {
    /** The person. */
    readonly person: UserLookupItemDto;
    /** What the route asks of them. */
    readonly role: ParticipantRole;
    /** The deadline of their stage in calendar days, if it has one: everybody of a stage carries the same. */
    readonly daysLimit?: number | undefined;
}

/** The people who act at the same time. */
export type RouteStage = readonly RouteMember[];

/** The stages of a route in order; a form never holds an empty one. */
export type RouteStages = readonly RouteStage[];

/** The longest deadline of a stage in days (matches DeadlineRules.MaxDays). */
export const maxDaysLimit = 365;

/**
 * The deadline of a stage.
 * @param stage The stage.
 * @returns The calendar days, or undefined without a deadline.
 */
export function limitOf(stage: RouteStage | undefined): number | undefined {
    return stage?.[0]?.daysLimit;
}

/**
 * Gives a stage a deadline, or takes it away.
 * @param stages The stages.
 * @param index The stage.
 * @param daysLimit The calendar days, or undefined for no deadline.
 * @returns The changed stages.
 */
export function limitStage(stages: RouteStages, index: number, daysLimit: number | undefined): RouteStages {
    return stages.map((stage, place) => (place === index ? stage.map((member) => ({ ...member, daysLimit })) : stage));
}

/**
 * The route of a document as the form keeps it.
 * @param stages The stages the server sent.
 * @returns The stages.
 */
export function stagesOfDocument(stages: readonly RouteStageEditDto[]): RouteStages {
    return stages.map((stage) => stage.participants.map(({ person, role }) => ({ person, role, daysLimit: stage.daysLimit ?? undefined })));
}

/**
 * The stages as the API takes them.
 * @param stages The stages of the form.
 * @returns The stages to send.
 */
export function stagesBody(stages: RouteStages): RouteStageInputDto[] {
    return stages.map((stage) => ({ participants: stage.map(({ person, role }) => ({ userId: person.id, role })), daysLimit: limitOf(stage) }));
}

/**
 * Everyone on a route.
 * @param stages The stages.
 * @returns The people in route order.
 */
export function membersOf(stages: RouteStages): RouteMember[] {
    return stages.flat();
}

/**
 * Whether two routes ask the same of the same people in the same stages with the same deadlines.
 * @param one A route.
 * @param other Another one.
 * @returns True for equal routes.
 */
export function sameStages(one: RouteStages, other: RouteStages): boolean {
    return (
        one.length === other.length &&
        one.every((stage, index) => {
            const twin = other[index] ?? [];
            return (
                stage.length === twin.length &&
                limitOf(stage) === limitOf(twin) &&
                stage.every((member, place) => member.person.id === twin[place]?.person.id && member.role === twin[place]?.role)
            );
        })
    );
}

/**
 * Whether the route waits for a participant of this role before it goes on (the others are only told of the document).
 * @param role The role.
 * @returns False for a copy for information.
 */
export function isBlocking(role: ParticipantRole): boolean {
    return role !== "Inform";
}

/**
 * Whether the route asks somebody for something: only such a document can be sent.
 * @param stages The stages.
 * @returns True when somebody signs, approves or acknowledges.
 */
export function asksSomebody(stages: RouteStages): boolean {
    return stages.some((stage) => stage.some((member) => isBlocking(member.role)));
}

/**
 * Whether somebody on the route signs with a key.
 * @param stages The stages.
 * @returns True with a signer.
 */
export function hasSigner(stages: RouteStages): boolean {
    return stages.some((stage) => stage.some((member) => member.role === "Sign"));
}

/**
 * Adds a person to a stage, whose deadline becomes theirs.
 * @param stages The stages.
 * @param member The person and their role.
 * @param stage The index of the stage; one that does not exist adds a new last stage.
 * @returns The changed stages.
 */
export function addMember(stages: RouteStages, member: RouteMember, stage: number): RouteStages {
    return stage < stages.length
        ? stages.map((item, index) => (index === stage ? [...item, { ...member, daysLimit: limitOf(item) }] : item))
        : [...stages, [member]];
}

/**
 * Takes a person off the route; a stage left empty goes with them.
 * @param stages The stages.
 * @param id The person.
 * @returns The changed stages.
 */
export function removeMember(stages: RouteStages, id: string): RouteStages {
    return stages.map((stage) => stage.filter((member) => member.person.id !== id)).filter((stage) => stage.length > 0);
}

/**
 * Gives a person another role.
 * @param stages The stages.
 * @param id The person.
 * @param role The role.
 * @returns The changed stages.
 */
export function changeRole(stages: RouteStages, id: string, role: ParticipantRole): RouteStages {
    return stages.map((stage) => stage.map((member) => (member.person.id === id ? { ...member, role } : member)));
}

/**
 * Whether a person can go to the neighbouring stage. Beyond either end of the route a new stage is made for them, which
 * changes nothing for a person who is alone in theirs.
 * @param stages The stages.
 * @param stage The index of their stage.
 * @param offset -1 for the stage before, 1 for the next one.
 * @returns True when the move changes the route.
 */
export function canMoveMember(stages: RouteStages, stage: number, offset: -1 | 1): boolean {
    const target = stage + offset;
    return (target >= 0 && target < stages.length) || (stages[stage]?.length ?? 0) > 1;
}

/**
 * Moves a person to the neighbouring stage, whose deadline becomes theirs, or to a new one beyond the end of the route.
 * @param stages The stages.
 * @param id The person.
 * @param offset -1 for the stage before, 1 for the next one.
 * @returns The changed stages.
 */
export function moveMember(stages: RouteStages, id: string, offset: -1 | 1): RouteStages {
    const from = stages.findIndex((stage) => stage.some((member) => member.person.id === id));
    const member = stages[from]?.find((item) => item.person.id === id);
    if (!member || !canMoveMember(stages, from, offset)) {
        return stages;
    }

    const rest = stages.map((stage) => stage.filter((item) => item !== member));
    const target = from + offset;
    const moved = { ...member, daysLimit: limitOf(stages[target]) };
    if (target < 0) {
        rest.unshift([moved]);
    } else {
        rest[target] = [...(rest[target] ?? []), moved];
    }

    return rest.filter((stage) => stage.length > 0);
}

/**
 * Swaps a stage with its neighbour.
 * @param stages The stages.
 * @param index The stage.
 * @param offset -1 to put it earlier, 1 later.
 * @returns The changed stages.
 */
export function moveStage(stages: RouteStages, index: number, offset: -1 | 1): RouteStages {
    const [stage, neighbour] = [stages[index], stages[index + offset]];
    if (!stage || !neighbour) {
        return stages;
    }

    return stages.map((item, place) => (place === index ? neighbour : place === index + offset ? stage : item));
}
