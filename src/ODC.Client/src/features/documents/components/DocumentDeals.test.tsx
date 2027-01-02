import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { DocumentDeals } from "./DocumentDeals";

describe("DocumentDeals", () => {
    it("links the deals the reader may open and only names the others", async () => {
        mockApi("get", "/api/v1/documents/{id}/deal-rooms", [
            { roomId: "deal-1", name: "Постачання", state: "Open", addedAt: "2026-12-01T09:00:00Z", showsDraft: false, canOpen: true },
            { roomId: "deal-2", name: "Оренда", state: "Closed", addedAt: "2026-12-01T09:00:00Z", showsDraft: false, canOpen: false },
        ]);
        renderPage(<DocumentDeals documentId="doc-1" />);

        expect(await screen.findByRole("link", { name: "Постачання" })).toHaveAttribute("href", "/deals/deal-1");
        expect(screen.getByText("Оренда")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Оренда" })).not.toBeInTheDocument();
    });

    it("shows nothing for a document without deals", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/deal-rooms", []);
        renderPage(<DocumentDeals documentId="doc-1" />);

        await expect.poll(() => calls.length).toBe(1);
        expect(screen.queryByRole("heading", { name: "Угоди" })).not.toBeInTheDocument();
    });
});
