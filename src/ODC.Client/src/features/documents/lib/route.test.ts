import { describe, expect, it } from "vitest";
import type { ParticipantRole } from "@/shared/api/schema";
import { makeCondition } from "@/features/documents/testing/helpers";
import {
    addMember,
    asksSomebody,
    canMoveMember,
    changeRole,
    conditionsOf,
    conditionStage,
    hasEuropeanInvitee,
    hasSigner,
    invitedMember,
    limitOf,
    limitStage,
    moveMember,
    moveStage,
    removeMember,
    sameStages,
    stagesBody,
    stagesOfDocument,
    withoutConditions,
    withoutInvited,
    type RouteMember,
    type RouteStages,
} from "./route";

/**
 * A person on a route.
 * @param id The identifier.
 * @param role The role.
 * @returns The person.
 */
function member(id: string, role: ParticipantRole = "Sign"): RouteMember {
    return { person: { id, fullName: id, email: "", position: null, photoId: null }, role };
}

/**
 * The people of a route by stage.
 * @param stages The stages.
 * @returns The identifiers.
 */
const ids = (stages: RouteStages) => stages.map((stage) => stage.map((item) => item.person.id).join("+"));

/** Two people at once, then one. */
const route: RouteStages = [[member("a"), member("b", "Approve")], [member("c")]];

describe("the people without an account", () => {
    /** Such a person. */
    const invitee = { name: "Мельник Анна", email: "Anna@example.com", taxNumber: null, edrpou: "12345678", europeanIdentifier: null };

    it("only ever sign", () => {
        const stages: RouteStages = [[invitedMember(invitee)]];

        expect(changeRole(stages, "invited:anna@example.com", "Approve")).toEqual(stages);
    });

    it("go back by the identifier of a certificate issued in the EU, which the route is asked about", () => {
        const european = { ...invitee, edrpou: null, europeanIdentifier: "PNOEE-38001085718" };
        const stages = stagesOfDocument([
            {
                participants: [{ person: null, addressee: null, invitee: { id: "place-1", ...european }, role: "Sign" }],
                daysLimit: null,
                conditions: [],
            },
        ]);

        expect(stagesBody(stages)[0]?.participants).toEqual([
            {
                invitedName: "Мельник Анна",
                invitedEmail: "Anna@example.com",
                invitedEuropeanIdentifier: "PNOEE-38001085718",
                role: "Sign",
            },
        ]);
        expect(hasEuropeanInvitee(stages)).toBe(true);
        expect(hasEuropeanInvitee([[invitedMember(invitee)]])).toBe(false);
    });

    it("keep the place the server knows and go back to it by what the author typed", () => {
        const stages = stagesOfDocument([
            {
                participants: [{ person: null, addressee: null, invitee: { id: "place-1", ...invitee }, role: "Sign" }],
                daysLimit: 3,
                conditions: [],
            },
        ]);

        expect(ids(stages)).toEqual(["place-1"]);
        expect(stagesBody(stages)).toEqual([
            {
                participants: [
                    {
                        invitedName: "Мельник Анна",
                        invitedEmail: "Anna@example.com",
                        invitedTaxNumber: undefined,
                        invitedEdrpou: "12345678",
                        role: "Sign",
                    },
                ],
                daysLimit: 3,
            },
        ]);
    });

    it("are left out of a saved route", () => {
        expect(ids(withoutInvited([[member("a"), invitedMember(invitee)], [invitedMember(invitee, "place-2")], [member("c")]]))).toEqual([
            "a",
            "c",
        ]);
    });
});

describe("the stages of a route", () => {
    it("adds a person to a stage or to a new one", () => {
        expect(ids(addMember(route, member("d"), 1))).toEqual(["a+b", "c+d"]);
        expect(ids(addMember(route, member("d"), 2))).toEqual(["a+b", "c", "d"]);
        expect(ids(addMember([], member("d"), 0))).toEqual(["d"]);
    });

    it("takes a person off, with the stage they were alone in", () => {
        expect(ids(removeMember(route, "a"))).toEqual(["b", "c"]);
        expect(ids(removeMember(route, "c"))).toEqual(["a+b"]);
    });

    it("moves a person to the neighbouring stage and makes one beyond the ends", () => {
        expect(ids(moveMember(route, "a", 1))).toEqual(["b", "c+a"]);
        expect(ids(moveMember(route, "a", -1))).toEqual(["a", "b", "c"]);
        expect(ids(moveMember(route, "c", -1))).toEqual(["a+b+c"]);
        // Alone in the last stage: another one after it would change nothing.
        expect(canMoveMember(route, 1, 1)).toBe(false);
        expect(moveMember(route, "c", 1)).toBe(route);
        expect(ids(moveMember([[member("a"), member("b")]], "a", 1))).toEqual(["b", "a"]);
        expect(moveMember(route, "nobody", 1)).toBe(route);
    });

    it("swaps stages within the route only", () => {
        expect(ids(moveStage(route, 0, 1))).toEqual(["c", "a+b"]);
        expect(ids(moveStage(route, 1, -1))).toEqual(["c", "a+b"]);
        expect(moveStage(route, 0, -1)).toBe(route);
    });

    it("tells what a route asks", () => {
        expect(asksSomebody([[member("a", "Inform")]])).toBe(false);
        expect(asksSomebody([[member("a", "Inform")], [member("b", "Acknowledge")]])).toBe(true);
        expect(hasSigner([[member("b", "Approve")]])).toBe(false);
        expect(hasSigner(route)).toBe(true);
    });

    it("compares people, roles and stages", () => {
        expect(sameStages(route, [...route])).toBe(true);
        expect(sameStages(route, changeRole(route, "c", "Approve"))).toBe(false);
        expect(sameStages(route, moveMember(route, "a", 1))).toBe(false);
        expect(sameStages(route, route.slice(1))).toBe(false);
    });

    it("gives a stage a deadline that stays with it, whoever joins or leaves", () => {
        const limited = limitStage(route, 0, 5);

        expect(limited.map(limitOf)).toEqual([5, undefined]);
        expect(limitOf(removeMember(limited, "a")[0])).toBe(5);
        expect(addMember(limited, member("d"), 0)[0]?.map((item) => item.daysLimit)).toEqual([5, 5, 5]);
        expect(moveMember(limited, "c", -1)[0]?.map((item) => item.daysLimit)).toEqual([5, 5, 5]);
        expect(moveMember(limited, "a", 1).map(limitOf)).toEqual([5, undefined]);
        // A new stage before the first one begins without a deadline.
        expect(moveMember(limited, "a", -1).map(limitOf)).toEqual([undefined, 5, undefined]);
        expect(moveStage(limited, 0, 1).map(limitOf)).toEqual([undefined, 5]);
        expect(sameStages(limited, route)).toBe(false);
        expect(sameStages(limitStage(limited, 0, undefined), route)).toBe(true);
        expect(stagesBody(limited).map((stage) => stage.daysLimit)).toEqual([5, undefined]);
    });

    it("gives a stage conditions that stay with it and are sent without their names", () => {
        const condition = makeCondition();
        const conditional = conditionStage(route, 0, [condition]);
        /**
         * How many conditions every stage has.
         * @param stages The stages.
         * @returns The numbers.
         */
        const counts = (stages: RouteStages) => stages.map((stage) => conditionsOf(stage).length);

        expect(counts(conditional)).toEqual([1, 0]);
        expect(counts(removeMember(conditional, "a"))).toEqual([1, 0]);
        expect(addMember(conditional, member("d"), 0)[0]?.map((item) => item.conditions?.length)).toEqual([1, 1, 1]);
        expect(counts(moveMember(conditional, "a", -1))).toEqual([0, 1, 0]);
        expect(moveMember(conditional, "a", 1)[1]?.map((item) => item.conditions)).toEqual([undefined, undefined]);
        expect(counts(moveStage(conditional, 0, 1))).toEqual([0, 1]);
        expect(sameStages(conditional, route)).toBe(false);
        expect(sameStages(conditional, conditionStage(route, 0, [{ ...condition, label: "Інша назва" }]))).toBe(true);
        expect(sameStages(conditional, conditionStage(route, 0, [{ ...condition, values: ["5"] }]))).toBe(false);
        expect(sameStages(withoutConditions(conditional), route)).toBe(true);
        expect(stagesBody(conditional).map((stage) => stage.conditions)).toEqual([
            [{ field: "sum", operator: "GreaterThan", values: ["100000"] }],
            undefined,
        ]);
    });

    it("sends the people with their roles", () => {
        expect(stagesBody(route)).toEqual([
            {
                participants: [
                    { userId: "a", role: "Sign" },
                    { userId: "b", role: "Approve" },
                ],
            },
            { participants: [{ userId: "c", role: "Sign" }] },
        ]);
    });
});
