import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import type { DocumentFieldDefinitionDto } from "@/shared/api/schema";
import { renderPage } from "@/test/render";
import { chooseOption, optionsOf } from "@/test/signing";
import { makeField } from "@/features/documents/testing/helpers";
import type { FieldValues } from "@/features/documents/lib/documentFields";
import { DocumentTypeFields } from "./DocumentTypeFields";

/** A field of every kind but the date. */
const fields: DocumentFieldDefinitionDto[] = [
    makeField({ isRequired: true, maxLength: 20 }),
    makeField({ key: "terms", label: "Умови", kind: "Multiline" }),
    makeField({ key: "sum", label: "Сума", kind: "Number" }),
    makeField({ key: "sort", label: "Різновид", kind: "Choice", options: ["Разовий", "Рамковий"] }),
    makeField({ key: "paid", label: "Сплачено", kind: "Flag" }),
];

/**
 * The fields with a state of their own, which is written out.
 * @param props Whether to show what is wrong.
 * @returns The fields and their values.
 */
function Example({ checked = false }: { readonly checked?: boolean }) {
    const [values, setValues] = useState<FieldValues>({});
    return (
        <>
            <DocumentTypeFields fields={fields} values={values} checked={checked} onChange={setValues} wideClass="wide" />
            <output>{JSON.stringify(values)}</output>
        </>
    );
}

describe("DocumentTypeFields", () => {
    it("gives every kind of field its control and collects the values by their keys", async () => {
        const { user } = renderPage(<Example />);

        const partner = await screen.findByRole("textbox", { name: /Контрагент/ });
        expect(partner).toHaveAttribute("maxlength", "20");
        await user.type(partner, "ТОВ");
        await user.type(screen.getByRole("textbox", { name: "Умови" }), "Оплата");
        await user.type(screen.getByRole("textbox", { name: "Сума" }), "12,5");
        expect(await optionsOf(user, "Різновид")).toEqual(["Не вказано", "Разовий", "Рамковий"]);
        await chooseOption(user, "Різновид", "Рамковий");
        await user.click(screen.getByRole("checkbox"));

        expect(JSON.parse(document.querySelector("output")?.textContent ?? "")).toEqual({
            partner: "ТОВ",
            terms: "Оплата",
            sum: "12,5",
            sort: "Рамковий",
            paid: "true",
        });
    });

    it("says what is wrong only when it is asked to, until it is put right", async () => {
        const { user, unmount } = renderPage(<Example />);
        await screen.findByRole("textbox", { name: /Контрагент/ });
        expect(screen.queryByText("Заповніть це поле.")).not.toBeInTheDocument();
        unmount();

        renderPage(<Example checked />);
        const partner = await screen.findByRole("textbox", { name: /Контрагент/ });
        expect(partner).toHaveAttribute("aria-invalid", "true");
        expect(screen.getByText("Заповніть це поле.")).toBeInTheDocument();
        await user.type(partner, "ТОВ");
        expect(screen.queryByText("Заповніть це поле.")).not.toBeInTheDocument();
    });
});
