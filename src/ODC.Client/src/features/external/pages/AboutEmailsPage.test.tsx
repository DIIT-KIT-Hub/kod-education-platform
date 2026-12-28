import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUser } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { AboutEmailsPage } from "./AboutEmailsPage";

/** What the cabinet tells of itself. */
const about = { siteUrl: "https://odc.example", senderDomain: "mail.odc.example", externalSigning: true };

describe("AboutEmailsPage", () => {
    it("names the address of the cabinet and the domain of its letters, beside the signs and in the sample", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        renderPage(<AboutEmailsPage />, { user: null });

        expect(await screen.findByText("https://odc.example")).toBeInTheDocument();
        expect(screen.getByText("@mail.odc.example")).toBeInTheDocument();
        const sample = within(screen.getByRole("figure"));
        expect(sample.getByText("<…@mail.odc.example>")).toBeInTheDocument();
        expect(sample.getByText("https://odc.example/…")).toBeInTheDocument();
        // The button of the picture is no button.
        expect(sample.queryByRole("button")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Ввести код запрошення" })).toHaveAttribute("href", "/sign");
        expect(screen.getByRole("button", { name: "English" })).toBeInTheDocument();
    });

    it("leads a visitor to the sign-in page and offers no code while nobody is invited without an account", async () => {
        mockApi("get", "/api/v1/external-signing/info", { ...about, externalSigning: false, senderDomain: null });
        renderPage(<AboutEmailsPage />, { user: null });

        expect(await screen.findByText("Уточніть у своєї організації")).toBeInTheDocument();
        const links = screen.getAllByRole("link", { name: "До сторінки входу" });
        expect(links).toHaveLength(2);
        links.forEach((link) => {
            expect(link).toHaveAttribute("href", "/");
        });
        expect(screen.queryByRole("link", { name: "Ввести код запрошення" })).not.toBeInTheDocument();
    });

    it("leads a signed-in person to the home page", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        renderPage(<AboutEmailsPage />, { user: makeUser() });

        expect(await screen.findAllByRole("link", { name: "На головну" })).toHaveLength(2);
    });

    it("keeps the advice when the addresses do not load, and reads them again on demand", async () => {
        mockApi("get", "/api/v1/external-signing/info", problem(503, "database_busy"));
        const { user } = renderPage(<AboutEmailsPage />, { user: null });

        expect(await screen.findByText("Не вдалося завантажити адреси")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Чого кабінет ніколи не просить" })).toBeInTheDocument();

        mockApi("get", "/api/v1/external-signing/info", about);
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));
        expect(await screen.findByText("https://odc.example")).toBeInTheDocument();
        expect(screen.queryByText("Не вдалося завантажити адреси")).not.toBeInTheDocument();
    });
});
