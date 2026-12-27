import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUserRef } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { DocumentViews } from "./DocumentViews";

describe("DocumentViews", () => {
    it("shows who opened the document and who has not yet", async () => {
        mockApi("get", "/api/v1/documents/{id}/views", {
            people: [
                {
                    person: makeUserRef(),
                    position: "Начальник відділу",
                    firstViewedAt: "2026-11-01T09:30:00Z",
                    lastViewedAt: "2026-11-02T09:30:00Z",
                    viewCount: 3,
                    lastDownloadedAt: "2026-11-02T10:00:00Z",
                    downloadCount: 1,
                },
            ],
            totalCount: 1,
            notOpened: [makeUserRef({ id: "u-9", fullName: "Бондар Богдан" })],
        });
        renderPage(<DocumentViews documentId="doc-1" />);

        expect(await screen.findByText("Уперше: 01.11.2026, 11:30")).toBeInTheDocument();
        expect(screen.getByText("Востаннє: 02.11.2026, 11:30")).toBeInTheDocument();
        expect(screen.getByText("Відкрито або завантажено файл: 02.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getByText("Ще не відкривали")).toBeInTheDocument();
        expect(screen.getByText("Бондар Богдан")).toBeInTheDocument();
    });

    it("shows ten of those who have not opened it at once", async () => {
        mockApi("get", "/api/v1/documents/{id}/views", {
            people: [],
            totalCount: 0,
            notOpened: Array.from({ length: 11 }, (_, index) => makeUserRef({ id: `u-${index}`, fullName: `Бондар ${index}` })),
        });
        const { user } = renderPage(<DocumentViews documentId="doc-1" />);

        expect(await screen.findAllByRole("listitem")).toHaveLength(10);
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getAllByRole("listitem")).toHaveLength(1);
        expect(screen.getByText("Бондар 10")).toBeInTheDocument();
    });

    it("shows nothing to whoever may not know, without an error", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/views", () => problem(403, "forbidden", "Немає доступу."));
        renderPage(<DocumentViews documentId="doc-1" />);

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByRole("heading", { name: "Перегляди" })).not.toBeInTheDocument();
        expect(screen.queryByText("Немає доступу.")).not.toBeInTheDocument();
    });

    it("shows nothing for a document that was sent to nobody", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/views", { people: [], totalCount: 0, notOpened: [] });
        renderPage(<DocumentViews documentId="doc-1" />);

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByRole("heading", { name: "Перегляди" })).not.toBeInTheDocument();
    });
});
