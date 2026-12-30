import { fireEvent, screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { type ContractForm, contractFormOf } from "./contractTerms";
import { ContractTermsFields, type ContractTermsFieldsProps } from "./ContractTermsFields";

/**
 * Shows the fields over a form that keeps what is typed.
 * @param initial What the form holds at first beside the empty terms.
 * @param options Whether the problems show and whether the form is the short one.
 * @returns The page and a reading of the form.
 */
function show(initial: Partial<ContractForm> = {}, options: Partial<Pick<ContractTermsFieldsProps, "checked" | "limited" | "below">> = {}) {
    mockApi("get", "/api/v1/contracts/units", [
        { id: "unit-1", name: "Юридичний відділ", code: "A-01", isOrganization: false, depth: 0 },
        { id: "unit-2", name: "Відділ закупівель", code: "A-02", isOrganization: false, depth: 1 },
    ]);
    mockApi("get", "/api/v1/contracts/people", [
        { id: "u-1", fullName: "Коваль Ірина", email: "iryna@example.com", position: "Юрист", photoId: null },
    ]);
    let current: ContractForm = { ...contractFormOf(null), ...initial };

    /** The fields with their form. */
    function Editor() {
        const [form, setForm] = useState(current);
        return (
            <ContractTermsFields
                checked={false}
                {...options}
                form={form}
                onChange={(next) => {
                    current = next;
                    setForm(next);
                }}
            />
        );
    }

    return { ...renderPage(<Editor />), form: () => current };
}

/**
 * Types a date and leaves its field, which takes it then.
 * @param label The field.
 * @param day The day, day first.
 */
function typeDate(label: string | RegExp, day: string): void {
    const field = screen.getByLabelText(label);
    fireEvent.change(field, { target: { value: day } });
    fireEvent.blur(field);
}

describe("ContractTermsFields", () => {
    it("keeps every term as it is typed", async () => {
        const { user, form } = show();

        await user.type(screen.getByRole("textbox", { name: /^Предмет договору/ }), "Постачання паперу");
        await user.type(screen.getByRole("textbox", { name: "Номер договору" }), "15/2");
        await user.type(screen.getByRole("textbox", { name: "Сума" }), "12 500,50");
        await user.click(screen.getByRole("checkbox", { name: "Сума з ПДВ" }));
        await user.type(screen.getByRole("textbox", { name: "Нотатки" }), "Оплата частинами");
        typeDate("Дата укладення", "10.01.2027");
        typeDate("Діє з", "11.01.2027");
        typeDate(/^Діє до/, "31.12.2027");

        expect(form()).toMatchObject({
            subject: "Постачання паперу",
            number: "15/2",
            amount: "12 500,50",
            includesVat: true,
            notes: "Оплата частинами",
            signedOn: "2027-01-10",
            startsOn: "2027-01-11",
            endsOn: "2027-12-31",
        });
    });

    it("takes a currency of the list or any other by its code", async () => {
        const { user, form } = show();
        expect(screen.queryByRole("textbox", { name: "Код валюти" })).not.toBeInTheDocument();

        await chooseOption(user, "Валюта", "EUR");
        expect(form().currency).toBe("EUR");
        await chooseOption(user, "Валюта", "Інша");
        await user.type(screen.getByRole("textbox", { name: "Код валюти" }), "chf");

        expect(form().currency).toBe("CHF");
        await chooseOption(user, "Валюта", "UAH");
        expect(screen.queryByRole("textbox", { name: "Код валюти" })).not.toBeInTheDocument();
    });

    it("asks for the terms of a prolongation only while there is one", async () => {
        const { user, form } = show();
        expect(screen.queryByRole("textbox", { name: /^На скільки місяців/ })).not.toBeInTheDocument();

        await user.click(screen.getByRole("checkbox", { name: /^Продовжується автоматично/ }));
        const months = screen.getByRole("textbox", { name: /^На скільки місяців/ });
        await user.clear(months);
        await user.type(months, "6");
        const notice = screen.getByRole("textbox", { name: /^За скільки днів повідомити/ });
        await user.clear(notice);
        await user.type(notice, "45");

        expect(form()).toMatchObject({ automatic: true, months: "6", noticeDays: "45" });
    });

    it("names what is wrong once the form is checked", () => {
        show({ amount: "багато", currency: "Z", automatic: true, months: "0", noticeDays: "400" }, { checked: true });

        for (const problem of [
            "Вкажіть предмет договору.",
            /^Вкажіть суму числом/,
            /^Вкажіть код валюти з трьох/,
            "Вкажіть останній день: від нього договір продовжується.",
            "Вкажіть від 1 до 120 місяців.",
            "Вкажіть від 1 до 365 днів.",
        ]) {
            expect(screen.getByText(problem)).toBeInTheDocument();
        }
    });

    it("chooses and takes off the responsible person and the unit", async () => {
        const { user, form } = show();

        await user.type(screen.getByRole("searchbox", { name: "Відповідальна особа" }), "Кова");
        await user.click(await screen.findByRole("button", { name: /Коваль Ірина/ }));
        expect(form().responsible?.id).toBe("u-1");
        await user.click(await screen.findByRole("button", { name: "Прибрати" }));
        expect(form().responsible).toBeNull();

        await chooseOption(user, "Відповідальний підрозділ", "Відділ закупівель");
        expect(form().unit).toEqual({ id: "unit-2", name: "Відділ закупівель" });
        await chooseOption(user, "Відповідальний підрозділ", "Не вказано");
        expect(form().unit).toBeNull();
    });

    it("keeps offering the unit the contract has, though it is no longer among the units of the person", async () => {
        show({ unit: { id: "unit-9", name: "Колишній відділ" } });

        await waitFor(() =>
            expect(screen.getByRole("combobox", { name: "Відповідальний підрозділ" })).toHaveTextContent("Колишній відділ"),
        );
    });

    it("leaves the people, the unit and the notes out of the short form and shows what stands below a field", () => {
        show({}, { limited: true, below: { amount: <span>Знайдено у файлі: 100</span> } });

        expect(screen.queryByRole("searchbox", { name: "Відповідальна особа" })).not.toBeInTheDocument();
        expect(screen.queryByRole("combobox", { name: "Відповідальний підрозділ" })).not.toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: "Нотатки" })).not.toBeInTheDocument();
        expect(screen.getByText("Знайдено у файлі: 100")).toBeInTheDocument();
    });
});
