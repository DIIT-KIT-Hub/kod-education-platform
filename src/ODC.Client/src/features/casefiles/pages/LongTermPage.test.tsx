import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { LongTermPage } from "./LongTermPage";

/** A document of a case. */
const item: Schemas["IntegrityItemDto"] = {
    documentId: "doc-1",
    registrationNumber: "2026/000001",
    title: "Наказ про відпустки",
    caseFile: { id: "case-1", year: 2026, index: "01-05", title: "Накази", state: "Closed" },
    failure: null,
    failedAt: null,
    acknowledgedAt: null,
    checkedAt: "2026-12-01T09:00:00Z",
    verifiableUntil: "2027-06-01T09:00:00Z",
};

/**
 * Mocks the report.
 * @param rows The documents.
 * @param isEnabled Whether the files are checked.
 * @returns The recorded calls.
 */
function mockReport(rows: Schemas["IntegrityItemDto"][], isEnabled = true) {
    return mockApi("get", "/api/v1/document-integrity", { isEnabled, intervalDays: 30, documents: makePage(rows) });
}

describe("LongTermPage", () => {
    it("lists the documents whose signatures end within a year, or within a chosen time", async () => {
        const calls = mockReport([item]);
        const { user } = renderPage(<LongTermPage />, { path: "/case-files/long-term" });

        expect(await screen.findByRole("link", { name: "Наказ про відпустки" })).toBeInTheDocument();
        expect(calls[0]?.query.get("Months")).toBe("12");

        await user.click(screen.getByRole("combobox", { name: "На скільки місяців наперед" }));
        await user.click(await screen.findByRole("option", { name: "36 міс. наперед" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("Months")).toBe("36"));

        await user.click(screen.getByRole("combobox", { name: "Що показати" }));
        await user.click(await screen.findByRole("option", { name: "Пошкоджені файли" }));
        await waitFor(() => expect(calls.at(-1)?.query.has("Months")).toBe(false));
        expect(screen.queryByRole("combobox", { name: "На скільки місяців наперед" })).not.toBeInTheDocument();
    });

    it("shows the damaged files and takes one to notice", async () => {
        const calls = mockReport([{ ...item, title: null, failure: "FileChanged", failedAt: "2026-12-10T09:00:00Z" }]);
        const noted = mockApi("post", "/api/v1/document-integrity/{id}/acknowledgement", 204);
        const { user } = renderPage(<LongTermPage />, { path: "/case-files/long-term", url: "/case-files/long-term?view=damaged" });

        expect(await screen.findByText("Файл документа змінено")).toBeInTheDocument();
        expect(screen.getByText("Ви не маєте доступу до цього документа")).toBeInTheDocument();
        expect(calls[0]?.query.has("Months")).toBe(false);

        await user.click(screen.getByRole("button", { name: "Взяти до відома" }));
        expect(await screen.findByText("Пошкодження взято до відома")).toBeInTheDocument();
        expect(noted[0]?.path).toBe("/api/v1/document-integrity/doc-1/acknowledgement");
    });

    it("opens the document by its row, whose case is no link and whose button stays its own", async () => {
        mockReport([{ ...item, failure: "FileChanged", failedAt: "2026-12-10T09:00:00Z" }]);
        mockApi("post", "/api/v1/document-integrity/{id}/acknowledgement", 204);
        const { user } = renderPage(<LongTermPage />, { path: "/case-files/long-term", url: "/case-files/long-term?view=damaged" });

        await user.click(await screen.findByRole("button", { name: "Взяти до відома" }));
        expect(await screen.findByText("Пошкодження взято до відома")).toBeInTheDocument();
        expect(screen.queryByTestId("location")).not.toBeInTheDocument();

        expect(screen.queryByRole("link", { name: "01-05 (2026)" })).not.toBeInTheDocument();
        await user.click(screen.getByText("01-05 (2026)"));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("sorts the report, and forgets the order when it shows the other one", async () => {
        const calls = mockReport([item]);
        const { user } = renderPage(<LongTermPage />, { path: "/case-files/long-term" });
        await screen.findByRole("link", { name: "Наказ про відпустки" });

        const keys = [
            ["Документ", "title"],
            ["Номер", "number"],
            ["Справа", "case"],
            ["Файли перевірено", "checked"],
            ["Підписи можна перевірити до", "until"],
        ] as const;
        for (const [title, key] of keys) {
            await user.click(screen.getByRole("button", { name: title }));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
        }

        await user.click(screen.getByRole("combobox", { name: "Що показати" }));
        await user.click(await screen.findByRole("option", { name: "Пошкоджені файли" }));
        await waitFor(() => expect(calls.at(-1)?.query.has("Months")).toBe(false));
        expect(calls.at(-1)?.query.has("SortBy")).toBe(false);

        await user.click(screen.getByRole("button", { name: "Виявлено" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe("failed"));
    });

    it("says that the check is off", async () => {
        mockReport([], false);
        renderPage(<LongTermPage />, { path: "/case-files/long-term" });

        expect(await screen.findByText("Регулярну перевірку файлів вимкнено")).toBeInTheDocument();
    });
});
