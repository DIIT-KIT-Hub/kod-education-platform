import { screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chatId, makeDetails, makeMessagePage, me } from "@/features/chats/testing/helpers";
import { Conversation } from "./Conversation";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/** The chat of a deal. */
const ofDeal = makeDetails({ kind: "Group", title: "Постачання", dealRoomId: "deal-1" });

describe("Conversation of a deal", () => {
    it("leads to the deal from the chats", async () => {
        mockApi("get", "/api/v1/chats/{id}", ofDeal);
        mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage([]));
        renderPage(<Conversation chatId={chatId} />, { user: me });

        expect(await screen.findByRole("heading", { name: "Постачання" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До угоди" })).toHaveAttribute("href", "/deals/deal-1");
    });

    it("has no header inside the deal and is only read once the deal is closed", async () => {
        mockApi("get", "/api/v1/chats/{id}", { ...ofDeal, isClosed: true });
        mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage([]));
        renderPage(<Conversation chatId={chatId} embedded />, { user: me });

        expect(await screen.findByText(/Угоду закрито\. Написати сюди вже не можна/)).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Постачання" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "До угоди" })).not.toBeInTheDocument();
        expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    });
});
