import type {
    InviteeEditDto,
    ParticipantRole,
    RouteAddresseeDto,
    RouteParticipantInputDto,
    RouteStageEditDto,
    RouteStageInputDto,
    StageConditionDto,
    UserLookupItemDto,
} from "@/shared/api/schema";

/** The most people on a route (matches Document.MaxSigners). */
export const maxParticipants = 50;

/** The most people without an account on a route (matches Invitee.MaxPerDocument). */
export const maxInvited = 10;

/**
 * A person without an account whom the author invites to sign: a key that carries one of the numbers, or the identifier of a
 * certificate issued in the EU, proves who they are.
 */
export type Invitee = Omit<InviteeEditDto, "id">;

/** The most seals of the organization on a route (matches RouteRules.MaxSeals); a stage has one at most. */
export const maxSeals = 3;

/**
 * A person of a route in a form.
 */
export interface RouteMember {
    /** The person; of a position or a group, how it is shown among the people. */
    readonly person: UserLookupItemDto;
    /** The position or the group the step is addressed to, instead of a person. */
    readonly addressee?: RouteAddresseeDto | undefined;
    /** The person without an account the step is for, instead of one of the cabinet. */
    readonly invitee?: Invitee | undefined;
    /** What the route asks of them. */
    readonly role: ParticipantRole;
    /** The deadline of their stage in calendar days, if it has one: everybody of a stage carries the same. */
    readonly daysLimit?: number | undefined;
    /** The conditions of their stage, if it has any: everybody of a stage carries the same. */
    readonly conditions?: readonly StageConditionDto[] | undefined;
}

/** The people who act at the same time. */
export type RouteStage = readonly RouteMember[];

/** The stages of a route in order; a form never holds an empty one. */
export type RouteStages = readonly RouteStage[];

/** The longest deadline of a stage in days (matches DeadlineRules.MaxDays). */
export const maxDaysLimit = 365;

/**
 * A position or a group in the place of a person on a route.
 * @param addressee The position or the group.
 * @returns What a form shows and tells it apart by.
 */
export function addresseeAsPerson(addressee: RouteAddresseeDto): UserLookupItemDto {
    // The same unit may stand on a route with several of its positions.
    const id = addressee.roleId ? `${addressee.sourceId}:${addressee.roleId}` : addressee.sourceId;
    return { id, fullName: addressee.name, email: "", position: null, photoId: null };
}

/**
 * The step of a position or a group.
 * @param addressee The position or the group.
 * @param role What is asked of whoever acts for it.
 * @returns The member of a route.
 */
export function addresseeMember(addressee: RouteAddresseeDto, role: ParticipantRole): RouteMember {
    return { person: addresseeAsPerson(addressee), addressee, role };
}

/**
 * The step of a person without an account: they only ever sign.
 * @param invitee The person.
 * @param id The place the server knows; a new one is told apart by its address.
 * @returns The member of a route.
 */
export function invitedMember(invitee: Invitee, id = `invited:${invitee.email.toLowerCase()}`): RouteMember {
    const { name, email, taxNumber, edrpou, europeanIdentifier } = invitee;
    return {
        person: { id, fullName: name, email, position: null, photoId: null },
        invitee: { name, email, taxNumber, edrpou, europeanIdentifier },
        role: "Sign",
    };
}

/**
 * Tells whether somebody on the route signs with a key issued in the EU: the server takes them only on a route whose
 * signature is for recipients in the EU.
 * @param stages The stages.
 * @returns Whether there is such a person.
 */
export function hasEuropeanInvitee(stages: RouteStages): boolean {
    return stages.some((stage) => stage.some(({ invitee }) => Boolean(invitee?.europeanIdentifier)));
}

/**
 * A route without the people who have no account: a saved route never keeps them.
 * @param stages The stages.
 * @returns The stages; one left empty goes away.
 */
export function withoutInvited(stages: RouteStages): RouteStages {
    return stages.map((stage) => stage.filter((member) => !member.invitee)).filter((stage) => stage.length > 0);
}

/**
 * By what the server names whose signatures are kept: the person, or the group or the unit of the position.
 * @param member The member of a route.
 * @returns The identifier.
 */
export function placeOf({ person, addressee }: RouteMember): string {
    return addressee?.sourceId ?? person.id;
}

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
 * The conditions of a stage: a document that does not meet them all is sent without it.
 * @param stage The stage.
 * @returns The conditions; none for a stage that is always on the route.
 */
export function conditionsOf(stage: RouteStage | undefined): readonly StageConditionDto[] {
    return stage?.[0]?.conditions ?? [];
}

/**
 * Gives a stage other conditions, or takes them away.
 * @param stages The stages.
 * @param index The stage.
 * @param conditions The conditions; none make the stage a usual one.
 * @returns The changed stages.
 */
export function conditionStage(stages: RouteStages, index: number, conditions: readonly StageConditionDto[]): RouteStages {
    const next = conditions.length > 0 ? conditions : undefined;
    return stages.map((stage, place) => (place === index ? stage.map((member) => ({ ...member, conditions: next })) : stage));
}

/**
 * Whether a route has a stage with a condition.
 * @param stages The stages.
 * @returns True with one at least.
 */
export function hasConditions(stages: RouteStages): boolean {
    return stages.some((stage) => conditionsOf(stage).length > 0);
}

/**
 * A route whose every stage is always there: only a base route keeps conditions.
 * @param stages The stages.
 * @returns The stages without conditions.
 */
export function withoutConditions(stages: RouteStages): RouteStages {
    return stages.map((stage) => stage.map((member) => ({ ...member, conditions: undefined })));
}

/**
 * Whether two stages have the same conditions, as the server compares them.
 * @param one The conditions of a stage.
 * @param other Those of another one.
 * @returns True for equal ones.
 */
function sameConditions(one: readonly StageConditionDto[], other: readonly StageConditionDto[]): boolean {
    return (
        one.length === other.length &&
        one.every((condition, index) => {
            const twin = other[index];
            return (
                condition.field === twin?.field &&
                condition.operator === twin.operator &&
                condition.values.length === twin.values.length &&
                condition.values.every((value, place) => value === twin.values[place])
            );
        })
    );
}

/**
 * The route of a document as the form keeps it.
 * @param stages The stages the server sent.
 * @returns The stages.
 */
export function stagesOfDocument(stages: readonly RouteStageEditDto[]): RouteStages {
    return stages.map((stage) =>
        stage.participants.flatMap(({ person, addressee, invitee, role }): RouteMember[] => {
            const ofStage = {
                daysLimit: stage.daysLimit ?? undefined,
                conditions: stage.conditions.length > 0 ? stage.conditions : undefined,
            };
            if (invitee) {
                return [{ ...invitedMember(invitee, invitee.id), ...ofStage }];
            }

            if (addressee) {
                return [{ ...addresseeMember(addressee, role), ...ofStage }];
            }

            return person ? [{ person, role, ...ofStage }] : [];
        }),
    );
}

/**
 * A step as the API takes it.
 * @param member The member of the route.
 * @returns The person, the position or the group, or the person without an account, with the role.
 */
function participantBody({ person, addressee, invitee, role }: RouteMember): RouteParticipantInputDto {
    if (invitee) {
        return {
            invitedName: invitee.name,
            invitedEmail: invitee.email,
            invitedTaxNumber: invitee.taxNumber ?? undefined,
            invitedEdrpou: invitee.edrpou ?? undefined,
            invitedEuropeanIdentifier: invitee.europeanIdentifier ?? undefined,
            role,
        };
    }

    return addressee
        ? { sourceKind: addressee.kind, sourceId: addressee.sourceId, roleId: addressee.roleId ?? undefined, role }
        : { userId: person.id, role };
}

/**
 * The stages as the API takes them.
 * @param stages The stages of the form.
 * @returns The stages to send.
 */
export function stagesBody(stages: RouteStages): RouteStageInputDto[] {
    return stages.map((stage) => {
        const conditions = conditionsOf(stage).map(({ field, operator, values }) => ({ field, operator, values: [...values] }));
        return {
            participants: stage.map(participantBody),
            daysLimit: limitOf(stage),
            ...(conditions.length > 0 ? { conditions } : {}),
        };
    });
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
 * Whether two routes ask the same of the same people in the same stages with the same deadlines and conditions.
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
                sameConditions(conditionsOf(stage), conditionsOf(twin)) &&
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
 * @returns True when somebody signs, seals, approves or acknowledges.
 */
export function asksSomebody(stages: RouteStages): boolean {
    return stages.some((stage) => stage.some((member) => isBlocking(member.role)));
}

/**
 * Whether somebody on the route works with a key: signs, or puts the seal of the organization.
 * @param stages The stages.
 * @returns True with a signer or a seal.
 */
export function hasSigner(stages: RouteStages): boolean {
    return stages.some((stage) => stage.some((member) => usesKey(member.role)));
}

/**
 * Whether a participant of this role works with a key.
 * @param role The role.
 * @returns True for a signature and for the seal of the organization.
 */
export function usesKey(role: ParticipantRole): boolean {
    return role === "Sign" || role === "Seal";
}

/**
 * Whether one more seal of the organization may go to a stage: a stage has one, a route {@link maxSeals}.
 * @param stages The stages.
 * @param stage The index of the stage; one that does not exist is a new one.
 * @returns True when the server would accept it.
 */
export function canAddSeal(stages: RouteStages, stage: number): boolean {
    const seals = membersOf(stages).filter((member) => member.role === "Seal").length;
    return seals < maxSeals && !stages[stage]?.some((member) => member.role === "Seal");
}

/**
 * Whether a stage holds more seals of the organization than one, which the server refuses.
 * @param stage The stage.
 * @returns True for two seals and more.
 */
export function hasExtraSeal(stage: RouteStage): boolean {
    return stage.filter((member) => member.role === "Seal").length > 1;
}

/**
 * What everybody of a stage carries alike.
 * @param stage The stage; none for a new one.
 * @returns The deadline and the conditions.
 */
function sharedBy(stage: RouteStage | undefined): Pick<RouteMember, "daysLimit" | "conditions"> {
    return { daysLimit: limitOf(stage), conditions: stage?.[0]?.conditions };
}

/**
 * Adds a person to a stage, whose deadline and conditions become theirs.
 * @param stages The stages.
 * @param member The person and their role.
 * @param stage The index of the stage; one that does not exist adds a new last stage.
 * @returns The changed stages.
 */
export function addMember(stages: RouteStages, member: RouteMember, stage: number): RouteStages {
    return stage < stages.length
        ? stages.map((item, index) => (index === stage ? [...item, { ...member, ...sharedBy(item) }] : item))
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
 * Gives a person another role; one without an account keeps signing.
 * @param stages The stages.
 * @param id The person.
 * @param role The role.
 * @returns The changed stages.
 */
export function changeRole(stages: RouteStages, id: string, role: ParticipantRole): RouteStages {
    return stages.map((stage) => stage.map((member) => (member.person.id === id && !member.invitee ? { ...member, role } : member)));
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
 * Moves a person to the neighbouring stage, whose deadline and conditions become theirs, or to a new one beyond the end of the
 * route.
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
    const moved = { ...member, ...sharedBy(stages[target]) };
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
