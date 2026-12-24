import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerConfirm, clearToastsAfterEach, findToast } from "@/features/admin/testing/helpers";
import { SignInProvidersPage } from "./SignInProvidersPage";

clearToastsAfterEach();

/** A provider of the tests. */
const provider: Schemas["SignInProviderDto"] = {
    id: "00000000-0000-7000-8000-000000000901",
    name: "Компанія",
    issuer: "https://login.idp.example",
    clientId: "odc-cabinet",
    domains: ["company.example", "fund.example"],
    isEnabled: true,
    linkedAccounts: 3,
    createdAt: "2026-12-20T08:00:00Z",
};

/**
 * Renders the page.
 * @param items The providers.
 * @param limit The most providers.
 * @returns The rendered page.
 */
function renderProviders(items: readonly Schemas["SignInProviderDto"][] = [provider], limit = 10) {
    mockApi("get", "/api/v1/sign-in-providers", {
        redirectUri: "https://odc.example.com/api/v1/auth/sso/callback",
        limit,
        items: [...items],
    });
    return renderPage(<SignInProvidersPage />, { path: "/admin/sign-in-providers" });
}

/**
 * The open dialog.
 * @returns The dialog.
 */
function openDialog(): HTMLElement {
    const dialog = document.querySelector<HTMLElement>("dialog[open]");
    if (dialog === null) {
        throw new Error("No dialog is open.");
    }

    return dialog;
}

describe("SignInProvidersPage", () => {
    it("shows the providers and the address to register", async () => {
        renderProviders();

        expect(await screen.findByRole("heading", { name: "Компанія" })).toBeInTheDocument();
        expect(screen.getByText("company.example, fund.example")).toBeInTheDocument();
        expect(screen.getByText("https://odc.example.com/api/v1/auth/sso/callback")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Скопіювати адресу" })).toBeInTheDocument();
    });

    it("adds a provider with every domain once", async () => {
        const calls = mockApi("post", "/api/v1/sign-in-providers", { id: provider.id });
        const { user } = renderProviders([]);

        await user.click(await screen.findByRole("button", { name: "Додати провайдера" }));
        const dialog = openDialog();
        await user.click(within(dialog).getByRole("button", { name: "Додати провайдера" }));
        expect(await within(dialog).findByText("Вкажіть назву.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await user.type(within(dialog).getByLabelText(/^Назва/), "Компанія");
        await user.type(within(dialog).getByLabelText(/^Адреса провайдера/), "https://login.idp.example");
        await user.type(within(dialog).getByLabelText(/^Ідентифікатор клієнта/), "odc-cabinet");
        await user.type(within(dialog).getByLabelText(/^Секрет клієнта/), "test-secret");
        await user.type(within(dialog).getByLabelText(/^Домени електронної пошти/), "company.example, Company.example");
        await user.click(within(dialog).getByRole("button", { name: "Додати провайдера" }));

        await findToast("Провайдера входу збережено");
        expect(calls[0]?.body).toEqual({
            name: "Компанія",
            issuer: "https://login.idp.example",
            clientId: "odc-cabinet",
            clientSecret: "test-secret",
            domains: ["company.example"],
            isEnabled: true,
        });
    });

    it("keeps the saved secret, and asks for it again for another client", async () => {
        const calls = mockApi("put", "/api/v1/sign-in-providers/{id}");
        const { user } = renderProviders();

        await user.click(await screen.findByRole("button", { name: "Змінити провайдера «Компанія»" }));
        const dialog = openDialog();
        const client = within(dialog).getByLabelText(/^Ідентифікатор клієнта/);
        await user.clear(client);
        await user.type(client, "another");
        await user.click(within(dialog).getByRole("button", { name: "Зберегти" }));
        expect(await within(dialog).findByText(/введіть секрет ще раз/)).toBeInTheDocument();

        await user.clear(client);
        await user.type(client, "odc-cabinet");
        await user.click(within(dialog).getByRole("button", { name: "Зберегти" }));

        await findToast("Провайдера входу збережено");
        expect(calls).toHaveLength(1);
        expect(calls[0]?.body).toMatchObject({ clientSecret: null, domains: ["company.example", "fund.example"] });
    });

    it("says why the server refused and keeps the form", async () => {
        mockApi(
            "put",
            "/api/v1/sign-in-providers/{id}",
            problem(409, "sign_in_provider_domain_taken", "Один із доменів уже належить іншому провайдеру."),
        );
        const { user } = renderProviders();

        await user.click(await screen.findByRole("button", { name: "Змінити провайдера «Компанія»" }));
        await user.click(within(openDialog()).getByRole("button", { name: "Зберегти" }));

        await findToast("Один із доменів уже належить іншому провайдеру.");
        expect(openDialog()).toBeInTheDocument();
    });

    it("deletes a provider after a confirmation", async () => {
        const calls = mockApi("delete", "/api/v1/sign-in-providers/{id}");
        const { user } = renderProviders();

        await user.click(await screen.findByRole("button", { name: "Видалити провайдера «Компанія»" }));
        expect(await answerConfirm(user, "Видалити провайдера")).toBe("Видалити провайдера «Компанія»?");

        await waitFor(() => expect(calls).toHaveLength(1));
        await findToast("Провайдера входу видалено");
    });

    it("offers no more providers than the cabinet takes", async () => {
        renderProviders([provider], 1);

        expect(await screen.findByRole("button", { name: "Додати провайдера" })).toBeDisabled();
        expect(screen.getByText(/Це найбільша кількість провайдерів: 1/)).toBeInTheDocument();
    });
});
