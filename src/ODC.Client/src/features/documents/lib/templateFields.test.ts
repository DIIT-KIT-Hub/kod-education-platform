import type { MessageDescriptor } from "@lingui/core";
import { describe, expect, it } from "vitest";
import type { DocumentTemplateOptionDto } from "@/shared/api/schema";
import { i18n } from "@/shared/i18n/i18n";
import { makeField } from "@/features/documents/testing/helpers";
import { automaticParts, splitFields } from "./templateFields";

/** A template with places of every source. */
const template: DocumentTemplateOptionDto = {
    id: "t-1",
    name: "Наказ про відпустку",
    documentTypeId: "order",
    typeName: "Наказ",
    fields: [
        { key: "number", label: "Реєстраційний номер", source: "Automatic" },
        { key: "date", label: "Дата реєстрації цифрами", source: "Automatic" },
        { key: "title", label: "Назва документа", source: "Title" },
        { key: "days", label: "Кількість днів", source: "TypeField" },
        { key: "date_long", label: "Дата реєстрації словами", source: "Automatic" },
        { key: "signer1_name", label: "Підписант 1", source: "Automatic" },
        { key: "signer1_position", label: "Посада підписанта 1", source: "Automatic" },
        { key: "case_index", label: "Індекс справи", source: "Automatic" },
    ],
};

/**
 * Translates a message as the components do.
 * @param message The message.
 * @returns The text.
 */
const translate = (message: MessageDescriptor) => i18n._(message);

describe("templateFields", () => {
    it("names what the cabinet fills in, each thing once, and an unknown place by the server's name", () => {
        expect(automaticParts(template.fields, translate)).toEqual(["номер", "дата", "підписанти", "Індекс справи"]);
        expect(automaticParts([], translate)).toEqual([]);
    });

    it("splits the fields of the type by whether the template holds them, in the order of the type", () => {
        const reason = makeField({ key: "reason", label: "Підстава" });
        // The title is the document's own here: a field of the type with that key would come as one of the type.
        const title = makeField({ key: "title", label: "Заголовок" });
        const days = makeField({ key: "days", label: "Кількість днів" });

        expect(splitFields([reason, title, days], template)).toEqual({ held: [days], rest: [reason, title] });
        expect(splitFields([reason, days], null)).toEqual({ held: [], rest: [reason, days] });
    });
});
