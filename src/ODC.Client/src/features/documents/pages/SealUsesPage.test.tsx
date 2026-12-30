import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { captureDownloads } from "@/test/downloads";
import type { Schemas } from "@/test/factories";
import { makePage } from "@/test/factories";
import { exportAs } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { SealUsesPage } from "./SealUsesPage";

/**
 * A use of the seal.
 * @param overrides The fields to change.
 * @returns The use.
 */
function makeUse(overrides: Partial<Schemas["SealUseDto"]> = {}): Schemas["SealUseDto"] {
    return {
        id: "use-1",
        usedAt: "2026-12-01T10:00:00Z",
        userId: "user-2",
        userName: "Бондар Олег Петрович",
        organizationName: "Ліцей № 1",
        organizationCode: "00032112",
        certificateSerialNumber: "5E984D526F82F38F",
        certificateIssuer: "КНЕДП",
        registrationNumber: "2026/000005",
        documentId: "doc-1",
        documentTitle: "Наказ про відпустку",
        isAnnulled: false,
        ...overrides,
    };
}

describe("SealUsesPage", () => {
    it("lists the uses and leads only to the documents the reader may open", async () => {
        mockApi("get", "/api/v1/documents/seal-uses/people", []);
        mockApi(
            "get",
            "/api/v1/documents/seal-uses",
            makePage([
                makeUse(),
                makeUse({ id: "use-2", documentId: null, documentTitle: null, registrationNumber: "2026/000006", isAnnulled: true }),
            ]),
        );
        const { user } = renderPage(<SealUsesPage />, { path: "/documents/seal-uses" });

        const link = await screen.findByRole("link", { name: /Наказ про відпустку/ });
        expect(link).toHaveAttribute("href", "/documents/doc-1");
        expect(screen.getByText("№ 2026/000006").closest("a")).toBeNull();
        expect(screen.getByText("Анульовано після змін документа")).toBeInTheDocument();
        expect(screen.getAllByText("ЄДРПОУ 00032112")).toHaveLength(2);

        // The row of a document out of reach opens nothing, the other one opens as a whole.
        await user.click(within(screen.getByText("№ 2026/000006").closest("tr") as HTMLElement).getByText("ЄДРПОУ 00032112"));
        expect(link).toBeInTheDocument();
        await user.click(within(link.closest("tr") as HTMLElement).getByText("ЄДРПОУ 00032112"));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("exports the journal", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/documents/seal-uses/people", []);
        mockApi("get", "/api/v1/documents/seal-uses", makePage([makeUse()]));
        const exported = mockApi("post", "/api/v1/documents/seal-uses/exports", () => file("seal-uses-2026.pdf"));
        const { user } = renderPage(<SealUsesPage />, { path: "/documents/seal-uses" });

        await exportAs(user, "PDF");

        await waitFor(() => expect(saved.map((item) => item.name)).toEqual(["seal-uses-2026.pdf"]));
        expect(exported[0]?.body).toEqual({ format: "Pdf" });
    });

    it("asks for ten uses, the newest first, and sorts by every column", async () => {
        mockApi("get", "/api/v1/documents/seal-uses/people", []);
        const calls = mockApi("get", "/api/v1/documents/seal-uses", makePage([makeUse()]));
        const { user } = renderPage(<SealUsesPage />, { path: "/documents/seal-uses" });
        await screen.findByRole("link", { name: /Наказ про відпустку/ });
        expect(calls[0]?.query.get("PageSize")).toBe("10");
        expect(calls[0]?.query.get("SortBy")).toBeNull();

        for (const [heading, key] of [
            ["Документ", "document"],
            ["Коли", "used"],
            ["Хто наклав", "person"],
            ["Організація", "organization"],
            ["Сертифікат", "certificate"],
        ] as const) {
            await user.click(within(await screen.findByRole("columnheader", { name: heading })).getByRole("button"));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
            expect(calls.at(-1)?.query.get("Descending")).toBe("false");
        }
    });

    it("filters by the person and takes the filter off when nothing is found", async () => {
        mockApi("get", "/api/v1/documents/seal-uses/people", [
            { id: "user-2", fullName: "Бондар Олег Петрович", photoId: null, position: null },
        ]);
        const calls = mockApi("get", "/api/v1/documents/seal-uses", ({ query }) =>
            Response.json(makePage(query.get("UserId") ? [] : [makeUse()])),
        );
        const { user } = renderPage(<SealUsesPage />, { path: "/documents/seal-uses" });

        await screen.findByRole("link", { name: /Наказ про відпустку/ });
        await chooseOption(user, "Хто наклав печатку", "Бондар Олег Петрович");
        await waitFor(() => expect(calls.at(-1)?.query.get("UserId")).toBe("user-2"));

        await user.click(await screen.findByRole("button", { name: "Скинути фільтри" }));
        expect(await screen.findByRole("link", { name: /Наказ про відпустку/ })).toBeInTheDocument();
    });

    it("keeps the days in the panel and takes one off by its chip", async () => {
        mockApi("get", "/api/v1/documents/seal-uses/people", []);
        const calls = mockApi("get", "/api/v1/documents/seal-uses", makePage([makeUse()]));
        const { user } = renderPage(<SealUsesPage />, {
            path: "/documents/seal-uses",
            url: "/documents/seal-uses?from=2026-12-01&to=2026-12-31",
        });

        await user.click(await screen.findByRole("button", { name: "Фільтри (2)" }));
        const range = within(screen.getByRole("group", { name: "Печатку накладено" }));
        expect(range.getByRole("textbox", { name: "Накладено від" })).toHaveValue("01.12.2026");
        expect(range.getByRole("textbox", { name: "Накладено до" })).toHaveValue("31.12.2026");

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Накладено до: 31.12.2026" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("To")).toBeNull());
        expect(calls.at(-1)?.query.get("From")).toBe("2026-12-01");
    });
});
