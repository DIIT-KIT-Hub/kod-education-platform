import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { DocumentChecks } from "./DocumentChecks";

/** What the cabinet found in an invoice. */
const checks: Schemas["DocumentChecksDto"] = {
    state: "Read",
    requisites: [
        { requisite: "Number", outcome: "Found" },
        { requisite: "Iban", outcome: "NotFoundInText" },
    ],
    contracts: [
        {
            contractId: "c-1",
            number: "2026/000007",
            title: "Договір поставки",
            amount: "Exceeds",
            contractAmount: 1000,
            total: 1200,
            currency: "UAH",
            counterparty: "Named",
        },
    ],
    duplicates: [{ documentId: "d-2", number: "2026/000008", title: "Рахунок за папір", isSame: false }],
};

describe("DocumentChecks", () => {
    it("tells in plain words what was found, compared and may be the same document", async () => {
        mockApi("get", "/api/v1/documents/{id}/checks", checks);
        renderPage(<DocumentChecks documentId="doc-1" />);

        expect(await screen.findByRole("heading", { name: "Перевірка" })).toBeInTheDocument();
        expect(screen.getByText("не знайдено в тексті")).toBeInTheDocument();
        expect(screen.getByText(/^За документами, доступними Вам, разом .+ це більше за суму договору/)).toBeInTheDocument();
        expect(screen.getByText("Контрагент документа є стороною договору.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Рахунок за папір/ })).toHaveAttribute("href", "/documents/d-2");
    });

    it("shows nothing to whoever the server refuses", async () => {
        const asked = mockApi("get", "/api/v1/documents/{id}/checks", () => problem(403, "forbidden", "Немає доступу."));
        renderPage(<DocumentChecks documentId="doc-1" />);

        await waitFor(() => expect(asked.length).toBeGreaterThan(0));
        expect(screen.queryByRole("heading", { name: "Перевірка" })).not.toBeInTheDocument();
        expect(screen.queryByText("Немає доступу.")).not.toBeInTheDocument();
    });
});
