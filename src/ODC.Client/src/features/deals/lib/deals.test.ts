import { describe, expect, it } from "vitest";
import { makeDealDocument } from "@/features/deals/testing/helpers";
import { dealTabOf, maxOfferSize, offerProblem, placeAfterMove, titleOfOffer } from "./deals";
import { lookOfEvent } from "./timeline";

describe("dealTabOf", () => {
    it("opens the documents for anything it does not know", () => {
        expect(dealTabOf(null, true)).toBe("documents");
        expect(dealTabOf("settings", true)).toBe("documents");
        expect(dealTabOf("members", true)).toBe("members");
    });

    it("has no discussion for whoever is not in the chat", () => {
        expect(dealTabOf("discussion", true)).toBe("discussion");
        expect(dealTabOf("discussion", false)).toBe("documents");
    });
});

describe("offerProblem", () => {
    it("takes the types the server takes, whatever the case of the extension", () => {
        expect(offerProblem(new File(["x"], "Акт.PDF"))).toBeNull();
        expect(offerProblem(new File(["x"], "run.exe"))).not.toBeNull();
        expect(offerProblem(new File(["x"], "pdf"))).not.toBeNull();
    });

    it("refuses an empty file and one that is too large", () => {
        const large = new File(["x"], "a.pdf");
        Object.defineProperty(large, "size", { value: maxOfferSize + 1 });
        expect(offerProblem(new File([], "a.pdf"))).not.toBeNull();
        expect(offerProblem(large)).not.toBeNull();
    });
});

describe("titleOfOffer", () => {
    it("leaves the extension out and keeps the other dots", () => {
        expect(titleOfOffer("Додаток 1.2.docx")).toBe("Додаток 1.2");
        expect(titleOfOffer(".pdf")).toBe(".pdf");
        expect(titleOfOffer(`${"а".repeat(400)}.pdf`)).toHaveLength(300);
    });
});

describe("placeAfterMove", () => {
    const documents = [makeDealDocument({ documentId: "a", position: 1 }), makeDealDocument({ documentId: "b", position: 4 })];

    it("takes the place of the neighbour the person sees, past the hidden ones", () => {
        expect(placeAfterMove(documents, "a", 1)).toBe(4);
        expect(placeAfterMove(documents, "b", -1)).toBe(1);
    });

    it("has no place at the ends", () => {
        expect(placeAfterMove(documents, "a", -1)).toBeNull();
        expect(placeAfterMove(documents, "b", 1)).toBeNull();
        expect(placeAfterMove(documents, "c", 1)).toBeNull();
    });
});

describe("lookOfEvent", () => {
    it("tells the events of the deal and of its documents apart", () => {
        const signed = lookOfEvent({ kind: null, documentEvent: "Signed" });
        expect(lookOfEvent({ kind: "OfferDeclined", documentEvent: null }).isRefusal).toBe(true);
        expect(signed).not.toBe(lookOfEvent({ kind: "Created", documentEvent: null }));
        expect(signed.isRefusal).toBeUndefined();
    });

    it("has words for an event it does not know", () => {
        expect(lookOfEvent({ kind: null, documentEvent: null }).title).toBeDefined();
    });
});
