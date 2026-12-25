import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { leavesPartiesOut, partiesOf, protocolOf } from "./contractProtocol";

/**
 * A participant of the contract who signed it.
 * @param userId The person.
 * @param changes What differs.
 * @returns The participant.
 */
function party(userId: string, changes: Partial<Schemas["DocumentParticipantDto"]> = {}): Schemas["DocumentParticipantDto"] {
    return {
        userId,
        fullName: userId,
        position: null,
        role: "Sign",
        status: "Signed",
        decidedAt: "2026-02-01T10:00:00Z",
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
 * A stage of the contract.
 * @param participants Its people.
 * @param changes What differs.
 * @returns The stage.
 */
function stage(
    participants: Schemas["DocumentParticipantDto"][],
    changes: Partial<Schemas["DocumentStageDto"]> = {},
): Schemas["DocumentStageDto"] {
    return { number: 1, isCurrent: false, participants, daysLimit: null, dueAt: null, addressees: [], conditions: [], ...changes };
}

describe("the start of a protocol", () => {
    it("reads the contract and the kind from the view", () => {
        expect(protocolOf(new URLSearchParams("disagreementsTo=doc-1"))).toEqual({ contractId: "doc-1", kind: "DisagreementsTo" });
        expect(protocolOf(new URLSearchParams("settlementTo=doc-1"))).toEqual({ contractId: "doc-1", kind: "SettlementTo" });
        expect(protocolOf(new URLSearchParams("route=r-1"))).toBeNull();
    });

    it("takes the parties stage by stage with their roles and deadlines", () => {
        const stages = partiesOf([stage([party("u-1", { role: "Approve" })], { daysLimit: 3 }), stage([party("u-2"), party("u-3")])]);

        expect(stages.map((members) => members.map(({ person, role, daysLimit }) => [person.id, role, daysLimit]))).toEqual([
            [["u-1", "Approve", 3]],
            [
                ["u-2", "Sign", undefined],
                ["u-3", "Sign", undefined],
            ],
        ]);
    });

    it("keeps of a group only whoever acted for it and drops a stage left empty", () => {
        const stages = [
            stage([
                party("u-1", { addressId: "a-1" }),
                party("u-2", { addressId: "a-1", status: "Superseded" }),
                party("u-3", { addressId: "a-2", status: "Pending", decidedAt: null }),
            ]),
            stage([party("u-4", { addressId: "a-3", status: "Pending", decidedAt: null })]),
        ];

        expect(partiesOf(stages).map((members) => members.map(({ person }) => person.id))).toEqual([["u-1"]]);
    });

    it("tells of a position nobody acted for", () => {
        const head: Schemas["StageAddresseeDto"] = { id: "a-1", kind: "Position", name: "Директор", role: "Sign", isUnfilled: false };

        expect(leavesPartiesOut({ stages: [stage([], { addressees: [head] })] })).toBe(true);
        expect(leavesPartiesOut({ stages: [stage([party("u-1", { addressId: "a-1" })], { addressees: [head] })] })).toBe(false);
    });
});
