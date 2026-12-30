import { describe, expect, it } from "vitest";
import {
    sameSource,
    sourceOf,
    sourceToSend,
    templateOptions,
    typeOfTemplate,
    withType,
    withUntold,
    type DocumentSource,
} from "./documentSource";

/** A source with something entered for every kind. */
const everything: DocumentSource = { kind: "file", templateId: "t-1", bodyHtml: "<p>Текст</p>" };

describe("documentSource", () => {
    it("starts with what the document is made of", () => {
        expect(sourceOf(null)).toEqual({ kind: "file", templateId: "", bodyHtml: "" });
        expect(sourceOf({ templateId: null, bodyHtml: null }).kind).toBe("file");
        expect(sourceOf({ templateId: "t-1", bodyHtml: null })).toEqual({ kind: "template", templateId: "t-1", bodyHtml: "" });
        expect(sourceOf({ templateId: null, bodyHtml: "<p>А</p>" })).toEqual({ kind: "text", templateId: "", bodyHtml: "<p>А</p>" });
    });

    it("compares and sends only what the chosen kind needs", () => {
        expect(sameSource(everything, { ...everything, templateId: "t-2", bodyHtml: "" })).toBe(true);
        expect(sameSource({ ...everything, kind: "template" }, { ...everything, kind: "template", templateId: "t-2" })).toBe(false);
        expect(sameSource({ ...everything, kind: "text" }, { ...everything, kind: "text", bodyHtml: "" })).toBe(false);
        expect(sameSource(everything, { ...everything, kind: "text" })).toBe(false);

        expect(sourceToSend(everything)).toEqual({ templateId: null, bodyHtml: null });
        expect(sourceToSend({ ...everything, kind: "template" })).toEqual({ templateId: "t-1", bodyHtml: null });
        expect(sourceToSend({ ...everything, kind: "text" })).toEqual({ templateId: null, bodyHtml: "<p>Текст</p>" });
    });

    it("takes what was typed and not told yet, an emptied text too", () => {
        expect(withUntold(everything, null)).toBe(everything);
        expect(withUntold(everything, { untold: () => null })).toBe(everything);
        expect(withUntold(everything, { untold: () => "<p>Новий</p>" })).toEqual({ ...everything, bodyHtml: "<p>Новий</p>" });
        expect(withUntold(everything, { untold: () => "" }).bodyHtml).toBe("");
    });

    it("offers the templates of every type by the type and the name, and the document its own one", () => {
        const templates = [{ id: "t-2", name: "Про відпустку", documentTypeId: "memo", typeName: "Службова записка", fields: [] }];
        const existing = { templateId: "t-1", type: { id: "order", name: "Наказ" } };

        expect(templateOptions(templates, null, "Обраний")).toEqual([{ value: "t-2", label: "Службова записка — Про відпустку" }]);
        expect(templateOptions(templates, existing, "Обраний")).toEqual([
            { value: "t-1", label: "Наказ — Обраний" },
            { value: "t-2", label: "Службова записка — Про відпустку" },
        ]);
        expect(templateOptions(templates, { ...existing, templateId: "t-2" }, "Обраний")).toHaveLength(1);

        expect(typeOfTemplate(templates, existing, "t-2")).toBe("memo");
        expect(typeOfTemplate(templates, existing, "t-1")).toBe("order");
        expect(typeOfTemplate(templates, null, "t-1")).toBeNull();
    });

    it("gives up a template of another type, and nothing else", () => {
        const source: DocumentSource = { ...everything, kind: "template" };

        expect(withType(source, "order", "order")).toBe(source);
        expect(withType(source, "order", "memo")).toEqual({ ...source, templateId: "" });
        const without = { ...source, templateId: "" };
        expect(withType(without, null, "memo")).toBe(without);
    });
});
