import { describe, expect, it } from "vitest";
import type { SignatureProfileDto } from "@/shared/api/schema";
import { makeRoute, makeRouteSigner } from "@/features/documents/testing/helpers";
import { findRoutes, followsRoute, missingOf, routeNamed, shortName, signatureFor, signatureToSave, signersOf } from "./savedRoutes";

const pades: SignatureProfileDto = { format: "PAdES", packaging: "Enveloped", level: "B-LT" };
const container: SignatureProfileDto = { format: "AsicE", packaging: "Enveloped", level: "B-LT" };

describe("saved routes", () => {
    it("parts those who may sign from those who may not", () => {
        const route = makeRoute({ signers: [makeRouteSigner("a", "Коваль Ірина"), makeRouteSigner("b", "Шевчук Петро", false)] });

        expect(signersOf(route).map((signer) => signer.id)).toEqual(["a"]);
        expect(missingOf(route).map((signer) => signer.id)).toEqual(["b"]);
    });

    it("signs a file in the saved format where the file allows it, else by its type", () => {
        expect(signatureFor(container, false)).toBe(container);
        expect(signatureFor(pades, true)).toBe(pades);
        expect(signatureFor(pades, false)).toEqual({ format: "CAdES", packaging: "Enveloped", level: "XL-CSK" });
        expect(signatureFor(null, true)).toEqual(pades);
    });

    it("keeps a format with the route only when the author chose another than the usual one", () => {
        expect(signatureToSave(pades, true, null)).toBeNull();
        expect(signatureToSave(container, true, null)).toEqual(container);
        // A format only an older document keeps is never saved.
        expect(signatureToSave({ format: "XAdES", packaging: "Detached", level: "B-LT" }, true, null)).toBeNull();
        // A route for PDFs used for another file does not lose its format.
        const route = makeRoute({ signature: pades });
        expect(signatureToSave(signatureFor(pades, false), false, route)).toEqual(pades);
    });

    it("notices every difference between a form and its route", () => {
        const route = makeRoute({ signers: [makeRouteSigner("a", "Коваль Ірина"), makeRouteSigner("b", "Шевчук Петро")] });
        const signers = signersOf(route);

        expect(followsRoute(route, signers, "Sequential", pades, true)).toBe(true);
        expect(followsRoute(route, signers, "Parallel", pades, true)).toBe(false);
        expect(followsRoute(route, signers.toReversed(), "Sequential", pades, true)).toBe(false);
        expect(followsRoute(route, signers.slice(1), "Sequential", pades, true)).toBe(false);
        expect(followsRoute(route, signers, "Sequential", container, true)).toBe(false);
    });

    it("finds routes by the name or by a person, and a taken name whatever its case", () => {
        const own = makeRoute({ id: "1", name: "Накази" });
        const shared = makeRoute({ id: "2", name: "Накази", isShared: true, signers: [makeRouteSigner("c", "Бондар Олег")] });

        expect(findRoutes([own, shared], "")).toHaveLength(2);
        expect(findRoutes([own, shared], "бондар").map((route) => route.id)).toEqual(["2"]);
        expect(routeNamed([own, shared], " НАКАЗИ ", true)?.id).toBe("2");
        expect(routeNamed([own], "Накази", true)).toBeUndefined();
    });

    it("shortens a name to the last name and an initial", () => {
        expect(shortName("Коваль Ірина Петрівна")).toBe("Коваль І.");
        expect(shortName("Коваль")).toBe("Коваль");
        expect(shortName("")).toBe("");
    });
});
