import { screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { type ContactDraft, emptyContact, maxContacts } from "@/features/counterparties/lib/counterparties";
import { renderPage } from "@/test/render";
import { ContactsField } from "./ContactsField";

/**
 * Shows the contacts over a list that keeps what is typed.
 * @param initial The contacts at first.
 * @param checked Whether the problems show.
 * @returns The page and a reading of the contacts.
 */
function show(initial: readonly ContactDraft[] = [], checked = false) {
    let current = initial;

    /** The field with its list. */
    function Editor() {
        const [contacts, setContacts] = useState(initial);
        return (
            <ContactsField
                contacts={contacts}
                checked={checked}
                onChange={(next) => {
                    current = next;
                    setContacts(next);
                }}
            />
        );
    }

    return { ...renderPage(<Editor />), contacts: () => current };
}

describe("ContactsField", () => {
    it("adds a person, takes the focus to the name and keeps every part of it", async () => {
        const { user, contacts } = show();
        expect(screen.getByText("Контактних осіб немає")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Додати контактну особу" }));
        const name = screen.getByRole("textbox", { name: /^Повне ім'я/ });
        await waitFor(() => expect(name).toHaveFocus());
        expect(screen.getByRole("heading", { name: "Контактна особа 1" })).toBeInTheDocument();

        await user.type(name, "Коваль Ірина");
        await user.type(screen.getByRole("textbox", { name: "Посада" }), "Бухгалтер");
        await user.type(screen.getByRole("textbox", { name: "Електронна пошта" }), "iryna@example.com");
        await user.type(screen.getByRole("textbox", { name: "Телефон" }), "+380441234567");
        await user.type(screen.getByRole("textbox", { name: "Примітка" }), "Дзвонити зранку");

        expect(contacts()[0]).toMatchObject({
            fullName: "Коваль Ірина",
            position: "Бухгалтер",
            email: "iryna@example.com",
            phone: "+380441234567",
            note: "Дзвонити зранку",
        });
        expect(screen.getByRole("heading", { name: "Коваль Ірина" })).toBeInTheDocument();
    });

    it("takes one person off, says so and gives the focus to the button that adds", async () => {
        const { user, contacts } = show([
            { ...emptyContact(), fullName: "Коваль Ірина" },
            { ...emptyContact(), fullName: "Бондар Олег" },
        ]);

        await user.click(screen.getByRole("button", { name: "Прибрати контактну особу: Коваль Ірина" }));

        expect(contacts().map((contact) => contact.fullName)).toEqual(["Бондар Олег"]);
        expect(screen.getByRole("status")).toHaveTextContent("Прибрано: Коваль Ірина");
        await waitFor(() => expect(screen.getByRole("button", { name: "Додати контактну особу" })).toHaveFocus());
    });

    it("adds no more than the greatest number and says how many that is", () => {
        show(Array.from({ length: maxContacts }, () => ({ ...emptyContact(), fullName: "Особа" })));

        expect(screen.getByRole("button", { name: "Додати контактну особу" })).toBeDisabled();
        expect(screen.getByText(new RegExp(`Найбільша кількість: ${maxContacts}`))).toBeInTheDocument();
    });

    it("names what is wrong with a person once the form is checked", () => {
        show([{ ...emptyContact(), email: "не пошта" }], true);

        expect(screen.getByText("Вкажіть ім'я контактної особи.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Електронна пошта" })).toHaveAttribute("aria-invalid", "true");
    });
});
