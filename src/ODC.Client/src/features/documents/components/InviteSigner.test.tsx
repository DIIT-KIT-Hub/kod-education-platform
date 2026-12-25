import { screen, within } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { invitedMember, maxInvited, stagesBody, type RouteStages } from "@/features/documents/lib/route";
import { RouteField } from "./RouteField";

/** What the form would send. */
let sent: ReturnType<typeof stagesBody> = [];

beforeEach(() => {
    sent = [];
    mockApi("get", "/api/v1/external-signing/info", { siteUrl: "https://odc.example", senderDomain: "odc.example", externalSigning: true });
});

/**
 * Renders the route of a document inside a form.
 * @param initial The stages it starts with.
 * @param invites Whether people without an account may be invited.
 * @returns The page and the number of times the outer form was sent.
 */
function renderField(initial: RouteStages = [], invites = true) {
    const submitted = { count: 0 };

    /**
     * Keeps the stages like the form of a document.
     * @returns The form.
     */
    function Form() {
        const [stages, setStages] = useState(initial);
        return (
            <form
                onSubmit={(event) => {
                    event.preventDefault();
                    submitted.count++;
                }}
            >
                <RouteField
                    stages={stages}
                    invites={invites}
                    onChange={(next) => {
                        sent = stagesBody(next);
                        setStages(next);
                    }}
                />
            </form>
        );
    }

    return { ...renderPage(<Form />), submitted };
}

describe("InviteSigner", () => {
    it("puts a person without an account on the route as a signer", async () => {
        const { user, submitted } = renderField();
        await user.click(await screen.findByRole("button", { name: "Запросити зовнішнього підписанта" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox", { name: /Прізвище, ім'я/ }), "Мельник Анна Іванівна");
        await user.type(dialog.getByRole("textbox", { name: /Електронна пошта/ }), "anna@example.com");
        await user.type(dialog.getByRole("textbox", { name: /РНОКПП/ }), "1234567899");
        await user.click(dialog.getByRole("button", { name: "Додати до маршруту" }));

        expect(await screen.findByText("Без облікового запису · підписує за запрошенням")).toBeInTheDocument();
        expect(screen.getByRole("combobox", { name: "Що має зробити Мельник Анна Іванівна" })).toBeDisabled();
        expect(sent).toEqual([
            {
                participants: [
                    {
                        invitedName: "Мельник Анна Іванівна",
                        invitedEmail: "anna@example.com",
                        invitedTaxNumber: "1234567899",
                        invitedEdrpou: undefined,
                        role: "Sign",
                    },
                ],
                daysLimit: undefined,
            },
        ]);
        expect(submitted.count).toBe(0);
    });

    it("asks for a number the key is recognized by", async () => {
        const { user } = renderField();
        await user.click(await screen.findByRole("button", { name: "Запросити зовнішнього підписанта" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox", { name: /Прізвище, ім'я/ }), "Мельник Анна");
        await user.type(dialog.getByRole("textbox", { name: /Електронна пошта/ }), "anna@example.com");
        await user.click(dialog.getByRole("button", { name: "Додати до маршруту" }));

        expect(
            await dialog.findByText("Вкажіть РНОКПП або код ЄДРПОУ: за ними кабінет упізнає ключ цієї людини."),
        ).toBeInTheDocument();
        expect(sent).toEqual([]);
    });

    it("says that the operator switched the invitations off", async () => {
        mockApi("get", "/api/v1/external-signing/info", { siteUrl: "https://odc.example", senderDomain: null, externalSigning: false });
        const { user } = renderField();
        await user.click(await screen.findByRole("button", { name: "Запросити зовнішнього підписанта" }));

        expect(await screen.findByText("Запрошення вимкнено")).toBeInTheDocument();
    });

    it("offers no invitation on a saved route or beyond the limit", () => {
        const first = renderField([], false);
        expect(screen.queryByRole("button", { name: "Запросити зовнішнього підписанта" })).not.toBeInTheDocument();
        first.unmount();

        renderField([
            Array.from({ length: maxInvited }, (_, index) =>
                invitedMember({ name: `Особа ${index}`, email: `p${index}@example.com`, taxNumber: null, edrpou: "12345678" }),
            ),
        ]);
        expect(screen.queryByRole("button", { name: "Запросити зовнішнього підписанта" })).not.toBeInTheDocument();
        expect(screen.getByText("Без облікового запису документ можуть підписати не більше 10 людей.")).toBeInTheDocument();
    });
});
