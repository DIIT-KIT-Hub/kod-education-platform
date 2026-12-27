import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { CounterpartiesImportPage } from "./CounterpartiesImportPage";

/**
 * An import report as the server returns it.
 * @param changes Changed fields.
 * @returns The report.
 */
function makeReport(changes: Partial<Schemas["CounterpartyImportReportDto"]> = {}): Schemas["CounterpartyImportReportDto"] {
    return { totalRows: 8, toCreate: 3, toUpdate: 5, applied: false, errors: [], ...changes };
}

/**
 * Picks a workbook in the drop zone.
 */
function pick(): void {
    fireEvent.change(document.querySelector('input[type="file"]') as HTMLInputElement, {
        target: { files: [new File(["PK"], "partners.xlsx")] },
    });
}

describe("CounterpartiesImportPage", () => {
    it("checks the file first and then imports it", async () => {
        const calls = mockApi("post", "/api/v1/counterparties/import", ({ query }) =>
            Response.json(makeReport({ applied: query.get("dryRun") === "false" })),
        );
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });
        expect(await screen.findByRole("button", { name: "Перевірити" })).toBeDisabled();

        pick();
        await user.click(screen.getByRole("button", { name: "Перевірити" }));
        expect(await screen.findByText("Помилок не знайдено.")).toBeInTheDocument();
        expect(calls[0]?.query.get("dryRun")).toBe("true");
        expect((calls[0]?.body as FormData).get("file")).toBeInstanceOf(File);

        await user.click(screen.getByRole("button", { name: "Імпортувати" }));
        expect(await screen.findByRole("heading", { name: "2. Імпорт виконано" })).toBeInTheDocument();
        expect(calls[1]?.query.get("dryRun")).toBe("false");
        expect(screen.getByRole("link", { name: "До контрагентів" })).toHaveAttribute("href", "/counterparties");
    });

    it("lists the errors by row and offers no import", async () => {
        mockApi(
            "post",
            "/api/v1/counterparties/import",
            makeReport({ errors: [{ row: 4, name: "ТОВ «Приклад»", message: "Неправильний код." }] }),
        );
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });
        await screen.findByRole("button", { name: "Перевірити" });

        pick();
        await user.click(screen.getByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText("Неправильний код.")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Імпортувати" })).not.toBeInTheDocument();
    });

    it("pages the errors by ten, sorts them all and starts anew with the next check", async () => {
        const errors = Array.from({ length: 12 }, (_, index) => ({
            row: index + 2,
            name: `Контрагент ${12 - index}`,
            message: "Неправильний код.",
        }));
        mockApi("post", "/api/v1/counterparties/import", makeReport({ errors }));
        const { user } = renderPage(<CounterpartiesImportPage />, { path: "/counterparties/import" });
        await screen.findByRole("button", { name: "Перевірити" });
        pick();
        await user.click(screen.getByRole("button", { name: "Перевірити" }));

        const table = await screen.findByRole("table", { name: "Помилки імпорту" });
        expect(within(table).getAllByText("Неправильний код.")).toHaveLength(10);
        expect(within(table).queryByText("Контрагент 1")).not.toBeInTheDocument();
        await user.click(within(table).getByRole("button", { name: "Назва" }));
        expect(await within(table).findByText("Контрагент 1")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Перевірити" }));
        await waitFor(() =>
            expect(within(screen.getByRole("table", { name: "Помилки імпорту" })).queryByText("Контрагент 1")).not.toBeInTheDocument(),
        );
    });
});
