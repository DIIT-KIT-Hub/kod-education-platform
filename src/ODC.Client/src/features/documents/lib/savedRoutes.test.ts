import { describe, expect, it } from "vitest";
import type { SignatureProfileDto } from "@/shared/api/schema";
import { inTurn, makeRoute, makeRouteMember } from "@/features/documents/testing/helpers";
import {
    findRoutes,
    followsRoute,
    missingOf,
    quickOf,
    routeNamed,
    shortName,
    signatureFor,
    signatureToSave,
    stagesOf,
} from "./savedRoutes";
import { changeRole, limitOf, membersOf } from "./route";

const pades: SignatureProfileDto = { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: false };
const container: SignatureProfileDto = { format: "AsicE", packaging: "Enveloped", level: "B-LT", international: false };

describe("saved routes", () => {
    it("parts those who may take part from those who may not, and drops a stage left empty", () => {
        const route = makeRoute({
            stages: inTurn(
                makeRouteMember("a", "Коваль Ірина", true, "Approve"),
                makeRouteMember("b", "Шевчук Петро", false),
                makeRouteMember("c", "Бондар Олег"),
            ),
        });

        expect(stagesOf(route).map((stage) => stage.map(({ person, role }) => [person.id, role]))).toEqual([
            [["a", "Approve"]],
            [["c", "Sign"]],
        ]);
        expect(missingOf(route).map((person) => person.id)).toEqual(["b"]);
    });

    it("keeps a person whose name or address the server did not tell", () => {
        const unnamed = { ...makeRouteMember("c", "x"), fullName: null, email: null };
        const route = makeRoute({ id: "9", name: "Накази", stages: inTurn(unnamed) });

        expect(membersOf(stagesOf(route)).map((member) => member.person)).toEqual([
            { id: "c", fullName: "", email: "", position: unnamed.position, photoId: unnamed.photoId },
        ]);
        expect(findRoutes([route], "накази").map((found) => found.id)).toEqual(["9"]);
        expect(findRoutes([route], "коваль")).toEqual([]);
    });

    it("gives the document the deadlines of the stages", () => {
        const route = makeRoute({
            stages: [
                { participants: [makeRouteMember("a", "Коваль Ірина")], daysLimit: 3, conditions: [] },
                ...inTurn(makeRouteMember("b", "Шевчук Петро")),
            ],
        });

        expect(stagesOf(route).map(limitOf)).toEqual([3, undefined]);
    });

    it("signs a file in the saved format where the file allows it, else by its type", () => {
        expect(signatureFor(container, false)).toBe(container);
        expect(signatureFor(pades, true)).toBe(pades);
        expect(signatureFor(pades, false)).toEqual({ format: "CAdES", packaging: "Enveloped", level: "XL-CSK", international: false });
        expect(signatureFor(null, true)).toEqual(pades);
    });

    it("keeps a format with the route only when the author chose another than the usual one", () => {
        expect(signatureToSave(pades, true, null)).toBeNull();
        expect(signatureToSave(container, true, null)).toEqual(container);
        // A format only an older document keeps is never saved.
        expect(signatureToSave({ format: "XAdES", packaging: "Detached", level: "B-LT", international: false }, true, null)).toBeNull();
        // A route for PDFs used for another file does not lose its format.
        const route = makeRoute({ signature: pades });
        expect(signatureToSave(signatureFor(pades, false), false, route)).toEqual(pades);
    });

    it("keeps a route for recipients in the EU one for files of any type", () => {
        const abroad: SignatureProfileDto = { ...pades, level: "B-LTA", international: true };
        expect(signatureFor(abroad, true)).toBe(abroad);
        expect(signatureFor(abroad, false)).toEqual({ format: "AsicE", packaging: "Enveloped", level: "B-LTA", international: true });
        // The format is the usual one of a PDF, but the choice is not.
        expect(signatureToSave({ ...pades, international: true }, true, null)).toEqual({ ...pades, international: true });

        const route = makeRoute({ signature: { ...pades, international: true } });
        expect(followsRoute(route, stagesOf(route), { ...pades, international: true }, true)).toBe(true);
        expect(followsRoute(route, stagesOf(route), pades, true)).toBe(false);
    });

    it("notices every difference between a form and its route", () => {
        const route = makeRoute({ stages: inTurn(makeRouteMember("a", "Коваль Ірина"), makeRouteMember("b", "Шевчук Петро")) });
        const stages = stagesOf(route);

        expect(followsRoute(route, stages, pades, true)).toBe(true);
        expect(followsRoute(route, [stages.flat()], pades, true)).toBe(false);
        expect(followsRoute(route, stages.toReversed(), pades, true)).toBe(false);
        expect(followsRoute(route, stages.slice(1), pades, true)).toBe(false);
        expect(followsRoute(route, changeRole(stages, "a", "Approve"), pades, true)).toBe(false);
        expect(followsRoute(route, stages, container, true)).toBe(false);
    });

    it("finds routes by the name or by a person, and a taken name whatever its case", () => {
        const own = makeRoute({ id: "1", name: "Накази" });
        const shared = makeRoute({ id: "2", name: "Накази", isShared: true, stages: inTurn(makeRouteMember("c", "Бондар Олег")) });

        expect(findRoutes([own, shared], "")).toHaveLength(2);
        expect(findRoutes([own, shared], "бондар").map((route) => route.id)).toEqual(["2"]);
        expect(routeNamed([own, shared], " НАКАЗИ ", true)?.id).toBe("2");
        expect(routeNamed([own], "Накази", true)).toBeUndefined();
    });

    it("shows both the base routes and the person's own in the form", () => {
        const routes = (count: number, isShared: boolean) =>
            Array.from({ length: count }, (_, index) => makeRoute({ id: `${isShared}-${index}`, isShared }));
        const counts = (base: number, own: number) => {
            const quick = quickOf([...routes(base, true), ...routes(own, false)]);
            return [quick.base.length, quick.own.length];
        };

        expect(counts(5, 5)).toEqual([2, 2]);
        expect(counts(1, 5)).toEqual([1, 3]);
        expect(counts(5, 1)).toEqual([3, 1]);
        expect(counts(0, 5)).toEqual([0, 4]);
    });

    it("shortens a name to the last name and an initial", () => {
        expect(shortName("Коваль Ірина Петрівна")).toBe("Коваль І.");
        expect(shortName("Коваль")).toBe("Коваль");
        expect(shortName("")).toBe("");
    });
});
