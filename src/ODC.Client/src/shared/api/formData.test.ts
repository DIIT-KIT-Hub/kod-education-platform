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

    it("keeps the names of files", () => {
        const form = toFormData({ files: [new File(["x"], "a.pdf"), new File(["y"], "b.png")], blob: new Blob(["z"]) });

        expect(form.getAll("files").map((file) => (file as File).name)).toEqual(["a.pdf", "b.png"]);
        expect(form.get("blob")).toBeInstanceOf(Blob);
    });
});
