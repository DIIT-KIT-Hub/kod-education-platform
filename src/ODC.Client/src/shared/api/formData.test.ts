import { describe, expect, it } from "vitest";
import { toFormData } from "./formData";

describe("toFormData", () => {
    it("adds text, numbers and yes/no as text, a list once per item and leaves out empty values", () => {
        const form = toFormData({ title: "Наказ", count: 2, submit: false, signerIds: ["a", "b"], description: null, base: undefined });

        expect([...form.keys()]).toEqual(["title", "count", "submit", "signerIds", "signerIds"]);
        expect(form.get("count")).toBe("2");
        expect(form.get("submit")).toBe("false");
        expect(form.getAll("signerIds")).toEqual(["a", "b"]);
    });

    it("names the fields of nested items by their place", () => {
        const form = toFormData({
            stages: [
                { participants: [{ userId: "a", role: "Sign" }] },
                {
                    participants: [
                        { userId: "b", role: null },
                        { userId: "c", role: "Inform" },
                    ],
                },
            ],
        });

        expect([...form.entries()]).toEqual([
            ["stages[0].participants[0].userId", "a"],
            ["stages[0].participants[0].role", "Sign"],
            ["stages[1].participants[0].userId", "b"],
            ["stages[1].participants[1].userId", "c"],
            ["stages[1].participants[1].role", "Inform"],
        ]);
    });

    it("keeps the names of files", () => {
        const form = toFormData({ files: [new File(["x"], "a.pdf"), new File(["y"], "b.png")], blob: new Blob(["z"]) });

        expect(form.getAll("files").map((file) => (file as File).name)).toEqual(["a.pdf", "b.png"]);
        expect(form.get("blob")).toBeInstanceOf(Blob);
    });
});
