import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerConfirm, choose, clearToastsAfterEach, findToast } from "@/features/admin/testing/helpers";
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
    kind: "OpenIdConnect",
    baseDn: null,
    mailAttribute: null,
    saml: null,
    revision: "1",
};

/** A directory of the tests. */
const directory: Schemas["SignInProviderDto"] = {
    ...provider,
    id: "00000000-0000-7000-8000-000000000902",
    name: "Каталог",
    issuer: "ldaps://dc1.company.example",
    clientId: "CN=odc,DC=company,DC=example",
    domains: ["people.example"],
    kind: "Directory",
    baseDn: "OU=People,DC=company,DC=example",
    mailAttribute: "Mail",
};

/** A certificate of the tests. */
const certificate: Schemas["SamlCertificateDto"] = {
    content: "QUJD",
    subject: "CN=Provider",
    thumbprint: "AA11BB22",
    notBefore: "2026-01-01T00:00:00Z",
    notAfter: "2099-01-01T00:00:00Z",
};

/** A SAML provider of the tests. */
const samlProvider: Schemas["SignInProviderDto"] = {
    ...provider,
    id: "00000000-0000-7000-8000-000000000903",
    name: "Фонд",
    issuer: "https://saml.idp.example/metadata",
    clientId: "",
    domains: ["fund.example"],
    kind: "Saml",
    saml: { ssoUrl: "https://saml.idp.example/sso", certificates: [certificate], subjectAttribute: null, emailAttribute: "mail" },
};

/**
 * Renders the page.
 * @param items The providers.
 * @param limit The most providers.
 * @param directoryHosts The directories the operator allows.
 * @returns The rendered page.
 */
function renderProviders(items: readonly Schemas["SignInProviderDto"][] = [provider], limit = 10, directoryHosts: string[] = []) {
    mockApi("get", "/api/v1/sign-in-providers", {
        redirectUri: "https://odc.example.com/api/v1/auth/sso/callback",
        limit,
        items: [...items],
        directoryHosts,
        saml: {
            entityId: "https://odc.example.com/api/v1/auth/sso/saml/metadata",
            acsUrl: "https://odc.example.com/api/v1/auth/sso/saml/acs",
            metadataUrl: "https://odc.example.com/api/v1/auth/sso/saml/metadata",
        },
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
        expect(calls[0]?.body).toMatchObject({ clientSecret: null, domains: ["company.example", "fund.example"], revision: "1" });
    });

    it("keeps what was typed when somebody else changed the provider meanwhile (R11-F04)", async () => {
        mockApi("put", "/api/v1/sign-in-providers/{id}", problem(409, "concurrency", "Провайдера вже змінено."));
        const { user } = renderProviders();

        await user.click(await screen.findByRole("button", { name: "Змінити провайдера «Компанія»" }));
        const name = within(openDialog()).getByLabelText(/^Назва/);
        await user.type(name, " 2");
        await user.click(within(openDialog()).getByRole("button", { name: "Зберегти" }));

        expect(await within(openDialog()).findByRole("button", { name: "Завантажити актуальну версію" })).toBeInTheDocument();
        expect(name).toHaveValue("Компанія 2");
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

    it("offers no directory until the operator allows a server, and says why", async () => {
        renderProviders();

        expect(await screen.findByText(/оператор кабінету ще не дозволив жодного сервера каталогу/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати каталог" })).not.toBeInTheDocument();
    });

    it("checks and adds a directory", async () => {
        const checks = mockApi("post", "/api/v1/sign-in-providers/directory-check", 204);
        const calls = mockApi("post", "/api/v1/sign-in-providers", { id: directory.id });
        const { user } = renderProviders([], 10, ["dc1.company.example", "dc2.company.example"]);

        await user.click(await screen.findByRole("button", { name: "Додати каталог" }));
        const dialog = openDialog();
        await user.click(within(dialog).getByRole("button", { name: "Перевірити з'єднання" }));
        expect(await within(dialog).findByText("Оберіть сервер.")).toBeInTheDocument();
        expect(checks).toHaveLength(0);

        await user.type(within(dialog).getByLabelText(/^Назва/), "Каталог");
        await choose(user, within(dialog).getByRole("combobox", { name: /^Сервер каталогу/ }), "dc2.company.example");
        await choose(user, within(dialog).getByRole("combobox", { name: /^Захист з'єднання/ }), "StartTLS, порт 389");
        await user.type(within(dialog).getByLabelText(/^Службовий обліковий запис/), directory.clientId);
        await user.type(within(dialog).getByLabelText(/^Пароль службового/), "test-secret");
        await user.type(within(dialog).getByLabelText(/^Де шукати людей/), "DC=company,DC=example");
        await user.type(within(dialog).getByLabelText(/^Домени електронної пошти/), "people.example");
        await user.click(within(dialog).getByRole("button", { name: "Перевірити з'єднання" }));
        await findToast(/З'єднання працює/);
        expect(checks[0]?.body).toEqual({
            providerId: null,
            address: "ldap://dc2.company.example",
            bindDn: directory.clientId,
            password: "test-secret",
            baseDn: "DC=company,DC=example",
            mailAttribute: "Mail",
        });

        await user.click(within(dialog).getByRole("button", { name: "Додати каталог" }));
        await findToast("Каталог збережено");
        expect(calls[0]?.body).toEqual({
            kind: "Directory",
            name: "Каталог",
            issuer: "ldap://dc2.company.example",
            clientId: directory.clientId,
            clientSecret: "test-secret",
            domains: ["people.example"],
            isEnabled: true,
            baseDn: "DC=company,DC=example",
            mailAttribute: "Mail",
        });
    });

    it("checks a saved directory with its saved password and asks for it again for another account", async () => {
        const checks = mockApi(
            "post",
            "/api/v1/sign-in-providers/directory-check",
            problem(400, "directory_credentials", "Каталог не прийняв службовий обліковий запис."),
        );
        const { user } = renderProviders([directory], 10, ["dc1.company.example"]);

        await user.click(await screen.findByRole("button", { name: "Змінити провайдера «Каталог»" }));
        const dialog = openDialog();
        await user.click(within(dialog).getByRole("button", { name: "Перевірити з'єднання" }));
        await findToast("Каталог не прийняв службовий обліковий запис.");
        expect(checks[0]?.body).toMatchObject({ providerId: directory.id, password: null });

        await user.type(within(dialog).getByLabelText(/^Службовий обліковий запис/), "X");
        await user.click(within(dialog).getByRole("button", { name: "Зберегти" }));
        expect(await within(dialog).findByText(/введіть пароль ще раз/)).toBeInTheDocument();
    });

    it("saves a directory with the version its form was opened with (R11-F04)", async () => {
        const calls = mockApi("put", "/api/v1/sign-in-providers/{id}", 204);
        const { user } = renderProviders([directory], 10, ["dc1.company.example"]);

        await user.click(await screen.findByRole("button", { name: "Змінити провайдера «Каталог»" }));
        await user.type(within(openDialog()).getByLabelText(/^Назва/), "!");
        await user.click(within(openDialog()).getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(calls[0]?.body).toMatchObject({ name: "Каталог!", revision: "1" }));
    });

    it("fills a SAML provider from its metadata and adds it", async () => {
        const reads = mockApi("post", "/api/v1/sign-in-providers/saml-metadata", {
            entityId: samlProvider.issuer,
            ssoUrl: "https://saml.idp.example/sso",
            certificates: [certificate],
            wantsSignedRequests: true,
        });
        const calls = mockApi("post", "/api/v1/sign-in-providers", { id: samlProvider.id });
        const { user } = renderProviders([]);

        await user.click(await screen.findByRole("button", { name: "Додати провайдера SAML" }));
        const dialog = openDialog();
        await user.type(within(dialog).getByLabelText(/^Адреса метаданих/), "https://saml.idp.example/metadata.xml");
        await user.click(within(dialog).getByRole("button", { name: "Заповнити з метаданих" }));

        await findToast(/Поля заповнено з метаданих/);
        expect(reads[0]?.body).toEqual({ metadata: null, address: "https://saml.idp.example/metadata.xml" });
        expect(within(dialog).getByLabelText(/^Ідентифікатор провайдера/)).toHaveValue(samlProvider.issuer);
        expect(within(dialog).getByText("AA11BB22")).toBeInTheDocument();
        expect(within(dialog).getByText("Провайдер просить підписані запити")).toBeInTheDocument();

        await user.type(within(dialog).getByLabelText(/^Назва/), "Фонд");
        await user.type(within(dialog).getByLabelText(/^Домени електронної пошти/), "fund.example");
        await user.click(within(dialog).getByRole("button", { name: "Додати провайдера SAML" }));
        expect(await within(dialog).findByText("Вкажіть цей атрибут або атрибут незмінного ідентифікатора.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await user.type(within(dialog).getByLabelText(/^Атрибут електронної пошти/), "mail");
        await user.click(within(dialog).getByRole("button", { name: "Додати провайдера SAML" }));
        await findToast("Провайдера входу збережено");
        expect(calls[0]?.body).toEqual({
            kind: "Saml",
            name: "Фонд",
            issuer: samlProvider.issuer,
            clientId: null,
            clientSecret: null,
            domains: ["fund.example"],
            isEnabled: true,
            saml: {
                ssoUrl: "https://saml.idp.example/sso",
                certificates: ["QUJD"],
                subjectAttribute: null,
                emailAttribute: "mail",
            },
        });
    });

    it("shows a SAML provider with its certificate, and what to register there", async () => {
        const calls = mockApi("put", "/api/v1/sign-in-providers/{id}", 204);
        const { user } = renderProviders([samlProvider]);

        expect(await screen.findByText("AA11BB22")).toBeInTheDocument();
        expect(screen.getByText("https://odc.example.com/api/v1/auth/sso/saml/acs")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Змінити провайдера «Фонд»" }));
        await user.type(within(openDialog()).getByLabelText(/^Назва/), "!");
        await user.click(within(openDialog()).getByRole("button", { name: "Зберегти" }));
        await waitFor(() =>
            expect(calls[0]?.body).toMatchObject({ kind: "Saml", name: "Фонд!", revision: "1", saml: { certificates: ["QUJD"] } }),
        );
    });

    it("shows ten providers at a time", async () => {
        const items = Array.from({ length: 11 }, (_, index) => ({ ...provider, id: `p-${index}`, name: `Провайдер ${index + 10}` }));
        const page = renderProviders(items, 20);

        expect(await screen.findByText("Провайдер 19")).toBeInTheDocument();
        expect(screen.queryByText("Провайдер 20")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getByText("Провайдер 20")).toBeInTheDocument();
        expect(screen.queryByText("Провайдер 19")).not.toBeInTheDocument();
    });

    it("offers no more providers than the cabinet takes", async () => {
        renderProviders([provider], 1);

        expect(await screen.findByRole("button", { name: "Додати провайдера" })).toBeDisabled();
        expect(screen.getByText(/Це найбільша кількість провайдерів: 1/)).toBeInTheDocument();
    });
});
