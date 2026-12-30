import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { ProfilePage } from "./ProfilePage";

/**
 * The profile as the server returns it.
 * @param overrides Changed fields.
 * @returns The profile.
 */
function makeProfile(overrides: Partial<Schemas["ProfileDto"]> = {}): Schemas["ProfileDto"] {
    return {
        id: "user-1",
        fullName: "Шевченко Тарас Григорович",
        lastName: "Шевченко",
        firstName: "Тарас",
        middleName: "Григорович",
        email: "taras@example.com",
        phoneNumber: null,
        positions: [
            {
                unitId: "unit-1",
                unitName: "Відділ кадрів",
                roleId: "role-1",
                roleName: "Кадровик",
                title: "Інспектор з кадрів",
                isPrimary: true,
            },
            { unitId: "unit-2", unitName: "Бухгалтерія", roleId: "role-2", roleName: "Працівник", title: null, isPrimary: false },
        ],
        modules: ["Documents", "Chats"],
        permissions: [
            { code: "documents.view", module: "Documents", title: "Перегляд документів", description: "Відкривати доступні документи" },
        ],
        twoFactorEnabled: true,
        recoveryCodesLeft: 8,
        createdAt: "2026-01-10T08:00:00Z",
        lastSignInAt: "2026-11-09T07:30:00Z",
        language: "uk",
        photoId: null,
        canEditPersonalData: false,
        taxNumber: null,
        taxNumberConfirmed: false,
        canEditTaxNumber: false,
        emailConfirmed: true,
        ...overrides,
    };
}

/**
 * Renders the profile page.
 * @param profile The profile.
 * @param user The signed-in user (with every permission).
 * @returns The rendered page.
 */
function renderProfile(profile: Schemas["ProfileDto"] = makeProfile(), user = makeUser()) {
    mockApi("get", "/api/v1/profile", profile);
    mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [], standsInFor: [], canRecord: true });
    return renderPage(<ProfilePage />, { path: "/profile", user });
}

describe("ProfilePage", () => {
    it("shows ten permissions at a time", async () => {
        const [permission] = makeProfile().permissions;
        const permissions = Array.from({ length: 12 }, (_, index) => ({
            ...(permission as Schemas["ProfileDto"]["permissions"][number]),
            code: `test.permission-${index + 1}`,
            title: `Дозвіл ${index + 1}`,
        }));
        const { user } = renderProfile(makeProfile({ permissions }));

        await user.click(await screen.findByText("Мої дозволи"));
        expect(screen.getByText("Дозвіл 10")).toBeInTheDocument();
        expect(screen.queryByText("Дозвіл 11")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getByText("Дозвіл 12")).toBeInTheDocument();
        expect(screen.queryByText("Дозвіл 10")).not.toBeInTheDocument();
    });

    it("shows the name, e-mail, 2FA, positions and permissions", async () => {
        renderProfile();

        expect(await screen.findByRole("heading", { name: "Шевченко Тарас Григорович" })).toBeInTheDocument();
        expect(screen.getByText("Двофакторна автентифікація")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Інспектор з кадрів/ })).toHaveAttribute("href", "/structure/unit-1");
        expect(screen.getByText("Відділ кадрів · роль «Кадровик»")).toBeInTheDocument();
        expect(screen.getByText("Основна")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Працівник/ })).toHaveAttribute("href", "/structure/unit-2");
        const permissions = screen.getByText("Мої дозволи").closest("details");
        expect(permissions).not.toHaveAttribute("open");
        expect(permissions).toHaveTextContent("Мої дозволи1");
        expect(screen.getByText("Перегляд документів")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Змінити фото" })).toHaveAttribute("href", "/account/photo");
    });

    it("names the positions without links for whoever may not open the structure", async () => {
        renderProfile(makeProfile(), makeUser({ permissions: [Permissions.documentsView] }));

        expect(await screen.findByText("Інспектор з кадрів")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: /Інспектор з кадрів/ })).not.toBeInTheDocument();
    });

    it("puts the person's data before the settings of the interface", async () => {
        renderProfile(makeProfile({ emailConfirmed: false }));

        await screen.findByRole("heading", { name: "Підтвердьте адресу" });
        const cards = screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);
        expect(cards).toEqual([
            "Шевченко Тарас Григорович",
            "Підтвердьте адресу",
            "Контакти",
            "РНОКПП",
            "Посади",
            "Відсутність і заступник",
            "Мова інтерфейсу",
            "Тема оформлення",
            "Кольори",
        ]);
    });

    it("says when no position is assigned", async () => {
        renderProfile(makeProfile({ positions: [] }));

        expect(await screen.findByText("Посад не призначено")).toBeInTheDocument();
        expect(screen.getByText("Посади призначає адміністратор Вашої організації або відділ кадрів.")).toBeInTheDocument();
    });

    it("lets an employee change only the phone, sending nothing else", async () => {
        const calls = mockApi("patch", "/api/v1/profile");
        const page = renderProfile();

        expect(await screen.findByRole("heading", { name: "Контакти" })).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: /Прізвище/ })).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Електронна пошта/ })).toBeDisabled();
        const save = screen.getByRole("button", { name: "Зберегти" });
        expect(save).toBeDisabled();

        await page.user.type(screen.getByRole("textbox", { name: "Телефон" }), "+380 50 111 22 33");
        await page.user.click(save);

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toEqual({
            lastName: null,
            firstName: null,
            middleName: null,
            email: null,
            phoneNumber: "+380 50 111 22 33",
        });
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
    });

    it("refuses a malformed phone number", async () => {
        const calls = mockApi("patch", "/api/v1/profile");
        const page = renderProfile();

        await page.user.type(await screen.findByRole("textbox", { name: "Телефон" }), "дзвоніть");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть номер телефону цифрами, наприклад +380 44 123 45 67.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);
    });

    it("lets an administrator change the names and e-mail and reloads the session", async () => {
        const calls = mockApi("patch", "/api/v1/profile");
        const context = mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const page = renderProfile(makeProfile({ canEditPersonalData: true }));

        const lastName = await screen.findByRole("textbox", { name: /Прізвище/ });
        await page.user.clear(lastName);
        await page.user.type(lastName, " Коваль ");
        await page.user.clear(screen.getByRole("textbox", { name: /По батькові/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toEqual({
            lastName: "Коваль",
            firstName: "Тарас",
            middleName: "",
            email: "taras@example.com",
            phoneNumber: null,
            authenticatorCode: null,
        });
        await waitFor(() => expect(context).toHaveLength(1));
    });

    it("asks for the authenticator code before changing the e-mail", async () => {
        const calls = mockApi("patch", "/api/v1/profile", () => problem(400, "step_up_required", "Невірний код."));
        const page = renderProfile(makeProfile({ canEditPersonalData: true }));

        const email = await screen.findByRole("textbox", { name: /Електронна пошта/ });
        await page.user.clear(email);
        await page.user.type(email, "new@example.com");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));
        expect(await screen.findByText("Введіть код із застосунку-автентифікатора.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await page.user.type(screen.getByRole("textbox", { name: /Код із застосунку-автентифікатора/ }), "654321");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toMatchObject({ email: "new@example.com", authenticatorCode: "654321" });
        expect(await screen.findByText("Невірний код.")).toBeInTheDocument();
    });

    it("asks for the names and a valid e-mail", async () => {
        const calls = mockApi("patch", "/api/v1/profile");
        const page = renderProfile(makeProfile({ canEditPersonalData: true }));

        await page.user.clear(await screen.findByRole("textbox", { name: /Прізвище/ }));
        await page.user.clear(screen.getByRole("textbox", { name: /Ім'я/ }));
        const email = screen.getByRole("textbox", { name: /Електронна пошта/ });
        await page.user.clear(email);
        await page.user.type(email, "не пошта");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть прізвище.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть ім'я.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть повну адресу, наприклад name@example.com.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);
    });

    it("reports a refused change and keeps the form", async () => {
        mockApi("patch", "/api/v1/profile", () => problem(409, "conflict", "Адреса вже використовується."));
        const page = renderProfile(makeProfile({ canEditPersonalData: true }));

        const email = await screen.findByRole("textbox", { name: /Електронна пошта/ });
        await page.user.clear(email);
        await page.user.type(email, "busy@example.com");
        await page.user.type(screen.getByRole("textbox", { name: /Код із застосунку-автентифікатора/ }), "123456");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Адреса вже використовується.")).toBeInTheDocument();
        expect(email).toHaveValue("busy@example.com");
    });

    it("saves the chosen interface language in the profile", async () => {
        const calls = mockApi("put", "/api/v1/auth/language");
        mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const page = renderProfile();

        await page.user.click(await screen.findByRole("radio", { name: /English/ }));

        await waitFor(() => expect(calls[0]?.body).toEqual({ language: "en" }));
    });

    it("reports a failed language change", async () => {
        mockApi("put", "/api/v1/auth/language", () => problem(400, "validation", "Мова не підтримується."));
        const page = renderProfile();

        await page.user.click(await screen.findByRole("radio", { name: /English/ }));

        expect(await screen.findByText("Мова не підтримується.")).toBeInTheDocument();
    });

    it("changes the theme and remembers it in this browser", async () => {
        const page = renderProfile();

        const themes = within(await screen.findByRole("radiogroup", { name: "Тема оформлення" }));
        expect(themes.getByRole("radio", { name: "Світла" })).toBeChecked();
        await page.user.click(themes.getByRole("radio", { name: "Темна" }));

        await waitFor(() => expect(themes.getByRole("radio", { name: "Темна" })).toBeChecked());
        expect(document.documentElement).toHaveAttribute("data-theme", "dark");
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
        await page.user.click(themes.getByRole("radio", { name: "Світла" }));
        expect(document.documentElement).toHaveAttribute("data-theme", "light");
    });

    it("shows the server's message when the profile cannot be loaded", async () => {
        mockApi("get", "/api/v1/profile", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<ProfilePage />, { path: "/profile" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });
    describe("the confirmation of the address", () => {
        it("is not offered for a proved address", async () => {
            renderProfile();

            expect(await screen.findByRole("heading", { name: "Контакти" })).toBeInTheDocument();
            expect(screen.queryByRole("heading", { name: "Підтвердьте адресу" })).not.toBeInTheDocument();
        });

        it("sends a code to an unproven address and confirms it with the typed code", async () => {
            const sent = mockApi("post", "/api/v1/profile/email/code", { token: "token-1", expiresAt: "2026-12-13T10:10:00Z" });
            const confirmed = mockApi("post", "/api/v1/profile/email/confirmation", 204);
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            expect(await screen.findByRole("heading", { name: "Підтвердьте адресу" })).toBeInTheDocument();
            expect(screen.getByText(/Адресу taras@example\.com ще не підтверджено/)).toBeInTheDocument();
            expect(screen.queryByRole("textbox", { name: /Код із листа/ })).not.toBeInTheDocument();

            await page.user.click(screen.getByRole("button", { name: "Надіслати код" }));
            expect(await screen.findByText("Код надіслано на taras@example.com")).toBeInTheDocument();
            expect(sent[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");

            mockApi("get", "/api/v1/profile", makeProfile({ emailConfirmed: true }));
            await page.user.type(screen.getByRole("textbox", { name: /Код із листа/ }), "123 456");
            await page.user.click(screen.getByRole("button", { name: "Підтвердити" }));

            expect(await screen.findByText("Електронну пошту підтверджено")).toBeInTheDocument();
            expect(sent[0]?.body).toEqual({ previousToken: null });
            expect(confirmed[0]?.body).toEqual({ token: "token-1", code: "123456" });
            await waitFor(() => expect(screen.queryByRole("heading", { name: "Підтвердьте адресу" })).not.toBeInTheDocument());
        });

        it("checks the code's form and shows a wrong code under the field", async () => {
            mockApi("post", "/api/v1/profile/email/code", { token: "token-1", expiresAt: "2026-12-13T10:10:00Z" });
            const confirmed = mockApi("post", "/api/v1/profile/email/confirmation", () =>
                problem(400, "email_code_invalid", "Код неправильний. Перевірте лист і введіть код ще раз."),
            );
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            await page.user.click(await screen.findByRole("button", { name: "Надіслати код" }));
            const field = await screen.findByRole("textbox", { name: /Код із листа/ });
            await page.user.type(field, "12");
            await page.user.click(screen.getByRole("button", { name: "Підтвердити" }));
            expect(await screen.findByText("Введіть шість цифр із листа.")).toBeInTheDocument();
            expect(confirmed).toHaveLength(0);

            await page.user.clear(field);
            await page.user.type(field, "654321");
            await page.user.click(screen.getByRole("button", { name: "Підтвердити" }));
            expect(await screen.findByText("Код неправильний. Перевірте лист і введіть код ще раз.")).toBeInTheDocument();
            expect(field).toHaveAttribute("aria-invalid", "true");
        });

        it("sends a pasted code without its unicode spaces and dashes (review R6-Y05)", async () => {
            mockApi("post", "/api/v1/profile/email/code", { token: "token-1", expiresAt: "2026-12-13T10:10:00Z" });
            const confirmed = mockApi("post", "/api/v1/profile/email/confirmation", 204);
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            await page.user.click(await screen.findByRole("button", { name: "Надіслати код" }));
            const field = await screen.findByRole("textbox", { name: /Код із листа/ });
            await page.user.click(field);
            await page.user.paste(" 123 –​456 ");
            await page.user.click(screen.getByRole("button", { name: "Підтвердити" }));

            await waitFor(() => expect(confirmed).toHaveLength(1));
            expect(confirmed[0]?.body).toEqual({ token: "token-1", code: "123456" });
        });

        it("sends the token it holds when it asks again, so the previous code still works (review R1-Y03)", async () => {
            let issued = 0;
            const sent = mockApi("post", "/api/v1/profile/email/code", () => {
                issued += 1;
                return json({ token: `token-${issued}`, expiresAt: "2026-12-13T10:10:00Z" });
            });
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            await page.user.click(await screen.findByRole("button", { name: "Надіслати код" }));
            await page.user.click(await screen.findByRole("button", { name: "Надіслати код ще раз" }));

            await waitFor(() => expect(sent).toHaveLength(2));
            expect(sent[0]?.body).toEqual({ previousToken: null });
            expect(sent[1]?.body).toEqual({ previousToken: "token-1" });
            expect(screen.getByText("Код діє 10 хвилин. Підійде й код із попереднього листа.")).toBeInTheDocument();
        });

        it("asks for a new code when the old one expired", async () => {
            mockApi("post", "/api/v1/profile/email/code", { token: "token-1", expiresAt: "2026-12-13T10:10:00Z" });
            mockApi("post", "/api/v1/profile/email/confirmation", () =>
                problem(400, "email_confirmation_invalid", "Код застарів або надісланий на іншу адресу. Надішліть новий код."),
            );
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            await page.user.click(await screen.findByRole("button", { name: "Надіслати код" }));
            await page.user.type(await screen.findByRole("textbox", { name: /Код із листа/ }), "654321");
            await page.user.click(screen.getByRole("button", { name: "Підтвердити" }));

            expect(await screen.findByText("Код застарів або надісланий на іншу адресу. Надішліть новий код.")).toBeInTheDocument();
            expect(screen.queryByRole("textbox", { name: /Код із листа/ })).not.toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Надіслати код" })).toBeInTheDocument();
        });

        it("reports a code that could not be sent", async () => {
            mockApi("post", "/api/v1/profile/email/code", () =>
                problem(503, "email_unavailable", "Надсилання листів не налаштовано, тому підтвердити адресу зараз неможливо."),
            );
            const page = renderProfile(makeProfile({ emailConfirmed: false }));

            await page.user.click(await screen.findByRole("button", { name: "Надіслати код" }));

            expect(
                await screen.findByText("Надсилання листів не налаштовано, тому підтвердити адресу зараз неможливо."),
            ).toBeInTheDocument();
            expect(screen.queryByRole("textbox", { name: /Код із листа/ })).not.toBeInTheDocument();
        });
    });

    describe("РНОКПП", () => {
        it("shows an employee their number and who enters it, with no field to change it", async () => {
            renderProfile(makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));

            expect(await screen.findByRole("heading", { name: "РНОКПП" })).toBeInTheDocument();
            expect(screen.getByText("1234567899")).toBeInTheDocument();
            expect(screen.getByText("Підтверджено")).toBeInTheDocument();
            expect(screen.getByText(/РНОКПП у Вашу картку працівника вносить адміністратор\./)).toBeInTheDocument();
            expect(screen.queryByRole("textbox", { name: "Номер, 10 цифр" })).not.toBeInTheDocument();
        });

        it("says when the number is missing or not yet confirmed", async () => {
            renderProfile(makeProfile({ taxNumber: null }));

            expect(await screen.findByText("Не вказано")).toBeInTheDocument();
            expect(screen.queryByText("Не підтверджено")).not.toBeInTheDocument();
            expect(screen.getByText(/Номер підтверджують один раз, під час першого підпису/)).toBeInTheDocument();
        });

        it("lets a platform administrator enter their own number and reads the profile again", async () => {
            const calls = mockApi("put", "/api/v1/profile/tax-number", 204);
            const page = renderProfile(makeProfile({ canEditTaxNumber: true }));

            const field = await screen.findByRole("textbox", { name: "Номер, 10 цифр" });
            expect(screen.getByText(/Ви адміністратор усіх організацій, тож вносите свій РНОКПП самі\./)).toBeInTheDocument();
            await page.user.type(field, "1234567899");
            mockApi("get", "/api/v1/profile", makeProfile({ canEditTaxNumber: true, taxNumber: "1234567899" }));
            await page.user.click(screen.getAllByRole("button", { name: "Зберегти" }).at(-1) as HTMLElement);

            expect(await screen.findByText("РНОКПП збережено")).toBeInTheDocument();
            expect(calls[0]?.body).toEqual({ taxNumber: "1234567899" });
            expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
            expect(await screen.findByText("Не підтверджено")).toBeInTheDocument();
        });

        it("checks the length and the check digit before sending", async () => {
            const calls = mockApi("put", "/api/v1/profile/tax-number", 204);
            const page = renderProfile(makeProfile({ canEditTaxNumber: true }));
            const field = await screen.findByRole("textbox", { name: "Номер, 10 цифр" });
            const save = screen.getAllByRole("button", { name: "Зберегти" }).at(-1) as HTMLElement;

            await page.user.type(field, "12345");
            await page.user.click(save);
            expect(await screen.findByText("РНОКПП має складатися з 10 цифр.")).toBeInTheDocument();

            await page.user.clear(field);
            await page.user.type(field, "1234567890");
            await page.user.click(save);
            expect(await screen.findByText("У РНОКПП помилка: контрольна цифра не збігається. Перевірте номер.")).toBeInTheDocument();
            expect(calls).toHaveLength(0);
        });

        it("removes the number when the field is emptied", async () => {
            const calls = mockApi("put", "/api/v1/profile/tax-number", 204);
            const page = renderProfile(makeProfile({ canEditTaxNumber: true, taxNumber: "1234567899", taxNumberConfirmed: true }));

            await page.user.clear(await screen.findByRole("textbox", { name: "Номер, 10 цифр" }));
            await page.user.click(screen.getAllByRole("button", { name: "Зберегти" }).at(-1) as HTMLElement);

            await waitFor(() => expect(calls).toHaveLength(1));
            expect(calls[0]?.body).toEqual({ taxNumber: null });
        });

        it("shows under the field that another account holds the number", async () => {
            mockApi(
                "put",
                "/api/v1/profile/tax-number",
                problem(409, "tax_number_taken", "Цей РНОКПП уже вказано в іншому обліковому записі."),
            );
            const page = renderProfile(makeProfile({ canEditTaxNumber: true }));

            await page.user.type(await screen.findByRole("textbox", { name: "Номер, 10 цифр" }), "1234567899");
            await page.user.click(screen.getAllByRole("button", { name: "Зберегти" }).at(-1) as HTMLElement);

            expect(await screen.findByText("Цей РНОКПП уже вказано в іншому обліковому записі.")).toBeInTheDocument();
            expect(screen.getByRole("textbox", { name: "Номер, 10 цифр" })).toHaveAttribute("aria-invalid", "true");
        });
    });
});
