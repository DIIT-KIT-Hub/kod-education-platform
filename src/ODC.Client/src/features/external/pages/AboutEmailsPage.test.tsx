import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { AboutEmailsPage } from "./AboutEmailsPage";

describe("AboutEmailsPage", () => {
    it("names the address of the cabinet and the domain of its letters", async () => {
        mockApi("get", "/api/v1/external-signing/info", {
            siteUrl: "https://odc.example",
            senderDomain: "mail.odc.example",
            externalSigning: true,
        });
        renderPage(<AboutEmailsPage />, { user: null });

        expect(await screen.findByText("https://odc.example")).toBeInTheDocument();
        expect(screen.getByText("@mail.odc.example")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Ввести код запрошення" })).toHaveAttribute("href", "/sign");
        expect(screen.getByRole("button", { name: "English" })).toBeInTheDocument();
    });

    it("keeps the advice when the addresses do not load", async () => {
        mockApi("get", "/api/v1/external-signing/info", problem(503, "database_busy"));
        renderPage(<AboutEmailsPage />, { user: null });

        expect(await screen.findByText("Не вдалося завантажити адреси")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Чого кабінет ніколи не просить" })).toBeInTheDocument();
    });
});
