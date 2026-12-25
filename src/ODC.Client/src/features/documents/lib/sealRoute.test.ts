import { describe, expect, it } from "vitest";
import type { DocumentListItemDto, ParticipantRole } from "@/shared/api/schema";
import { askedOf } from "@/features/documents/lib/selection";
import { canAddSeal, hasExtraSeal, usesKey, type RouteStage } from "./route";

/**
 * A stage of people in these roles.
 * @param roles The roles.
 * @returns The stage.
 */
function stage(...roles: ParticipantRole[]): RouteStage {
    return roles.map((role, index) => ({
        person: { id: `${role}-${index}`, fullName: "Коваль Ірина", email: "", position: null, photoId: null },
        role,
    }));
}

describe("the seal of the organization on a route", () => {
    it("is put with a key, like a signature", () => {
        expect(usesKey("Seal")).toBe(true);
        expect(usesKey("Sign")).toBe(true);
        expect(usesKey("Approve")).toBe(false);
    });

    it("fits a stage once and a route three times", () => {
        expect(canAddSeal([stage("Sign")], 0)).toBe(true);
        expect(canAddSeal([stage("Sign", "Seal")], 0)).toBe(false);
        expect(canAddSeal([stage("Sign", "Seal")], 1)).toBe(true);
        expect(canAddSeal([stage("Seal"), stage("Seal"), stage("Seal")], 3)).toBe(false);
    });

    it("tells a stage that holds two", () => {
        expect(hasExtraSeal(stage("Seal", "Sign"))).toBe(false);
        expect(hasExtraSeal(stage("Seal", "Seal"))).toBe(true);
    });

    it("is never put on several documents at once", () => {
        expect(askedOf({ canAct: true, awaitedRole: "Seal", acquaintance: null } as DocumentListItemDto)).toBeNull();
    });
});
