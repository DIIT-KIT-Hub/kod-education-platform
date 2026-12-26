import { screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { emitLive, reconnectLive } from "@/shared/realtime/fakeLive";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chatKeys, type ChatThread } from "@/features/chats/api/chatsApi";
import {
    chatId,
    makeDetails,
    makeMember,
    makeMessage,
    makeMessagePage,
    makeSummary,
    maria,
    me,
    meRef,
} from "@/features/chats/testing/helpers";
import { useTyping } from "@/features/chats/lib/typing";
import { ChatSync, useUnreadChats } from "./ChatSync";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/** Another chat of the user. */
const otherChat = "10000000-0000-7000-8000-000000000002";

/**
 * Shows the badge of the menu and who is typing in the chat of the tests.
 * @returns The probe.
 */
function Probe() {
    const unread = useUnreadChats(true);
    const typing = useTyping(chatId);
    return (
        <>
            <ChatSync />
            <output aria-label="Непрочитані">{unread}</output>
            <output aria-label="Друкують">{typing.map((user) => user.fullName).join(", ")}</output>
        </>
    );
}

/**
 * Renders the sync with a loaded conversation, its members and the chat list.
 * @param url The address of the page.
 * @returns The page.
 */
function renderSync(url = "/") {
    const page = renderPage(<Probe />, { path: url === "/" ? "/" : "/chats/:chatId", url });
    page.queryClient.setQueryData<ChatThread>(chatKeys.thread(chatId), { messages: [makeMessage(1)], hasOlder: false });
    page.queryClient.setQueryData(chatKeys.details(chatId), makeDetails({ lastSequence: 1 }));
    return page;
}

/**
 * Whether a cached query waits to be read again.
 * @param page The page.
 * @param key The query key.
 * @returns The state.
 */
function invalidated(page: ReturnType<typeof renderSync>, key: readonly unknown[]): boolean {
    return page.queryClient.getQueryState(key)?.isInvalidated ?? false;
}

/**
 * The messages of the loaded conversation.
 * @param page The page.
 * @returns Their numbers and texts.
 */
function thread(page: ReturnType<typeof renderSync>): string[] {
    return (page.queryClient.getQueryData<ChatThread>(chatKeys.thread(chatId))?.messages ?? []).map((m) => `${m.sequence}:${m.text}`);
}

/** The chat list the server answers. */
let lists = 0;

beforeEach(() => {
    lists = 0;
    mockApi("get", "/api/v1/chats", () => {
        lists++;
        return Response.json([makeSummary({ lastSequence: 1, unreadCount: 2 })]);
    });
});

describe("ChatSync", () => {
    it("puts a new message into the conversation and the list, counts it unread and ends its author's typing", async () => {
        const page = renderSync();
        await waitFor(() => expect(screen.getByRole("status", { name: "Непрочитані" })).toHaveTextContent("2"));
        await waitFor(() => expect(lists).toBe(1));

        emitLive("ChatTyping", chatId, maria);
        await waitFor(() => expect(screen.getByRole("status", { name: "Друкують" })).toHaveTextContent(maria.fullName));

        emitLive("ChatMessageAdded", makeMessage(2, { text: "Привіт" }));
        expect(thread(page)).toEqual(["1:Повідомлення 1", "2:Привіт"]);
        await waitFor(() => expect(screen.getByRole("status", { name: "Непрочитані" })).toHaveTextContent("3"));
        await waitFor(() => expect(screen.getByRole("status", { name: "Друкують" })).toHaveTextContent(""));
        expect(invalidated(page, chatKeys.list)).toBe(false);
        expect(invalidated(page, chatKeys.details(chatId))).toBe(false);

        // The user's own message (from another tab) reads the chat to its end.
        emitLive("ChatMessageAdded", makeMessage(3, { author: meRef }));
        await waitFor(() => expect(screen.getByRole("status", { name: "Непрочитані" })).toHaveTextContent("0"));
    });

    it("reads the list again for a chat it does not hold and the members after someone joined or left", async () => {
        const page = renderSync();
        await waitFor(() => expect(lists).toBe(1));

        emitLive("ChatMessageAdded", makeMessage(1, { chatId: otherChat }));
        await waitFor(() => expect(lists).toBe(2));

        emitLive("ChatMessageAdded", makeMessage(2, { kind: "System", event: "MembersAdded", author: meRef }));
        expect(invalidated(page, chatKeys.details(chatId))).toBe(true);
    });

    it("applies edits, renames, cleared histories and what others read", async () => {
        const page = renderSync();
        await waitFor(() => expect(lists).toBe(1));

        emitLive("ChatMessageChanged", makeMessage(1, { text: "Виправлено", editedAt: "2026-11-08T09:00:00Z" }));
        expect(thread(page)).toEqual(["1:Виправлено"]);
        await waitFor(() => expect(lists).toBe(2));

        emitLive("ChatChanged", chatId);
        expect(invalidated(page, chatKeys.details(chatId))).toBe(true);
        await waitFor(() => expect(lists).toBe(3));

        page.queryClient.setQueryData(chatKeys.details(chatId), makeDetails({ members: [makeMember(meRef), makeMember(maria)] }));
        emitLive("ChatRead", chatId, maria.id, 1);
        const members = page.queryClient.getQueryData<ReturnType<typeof makeDetails>>(chatKeys.details(chatId))?.members ?? [];
        expect(members.find((member) => member.user.id === maria.id)?.lastReadSequence).toBe(1);
        expect(members.find((member) => member.user.id === me.id)?.lastReadSequence).toBe(0);

        emitLive("ChatHistoryCleared", chatId);
        await waitFor(() => expect(invalidated(page, chatKeys.thread(chatId))).toBe(true));
        expect(thread(page)).toEqual([]);
        await waitFor(() => expect(lists).toBe(4));
    });

    it("does not read the list again when a message that is not its preview changes", async () => {
        mockApi("get", "/api/v1/chats", () => {
            lists++;
            return Response.json([makeSummary({ lastSequence: 2 })]);
        });
        const page = renderSync();
        await waitFor(() => expect(lists).toBe(1));

        emitLive("ChatMessageChanged", makeMessage(1, { reactions: [{ kind: "Like", userIds: [maria.id] }] }));
        expect(page.queryClient.getQueryState(chatKeys.list)?.fetchStatus).toBe("idle");
        expect(invalidated(page, chatKeys.list)).toBe(false);

        emitLive("ChatMessageChanged", makeMessage(1, { isDeleted: true, body: "", text: "" }));
        await waitFor(() => expect(lists).toBe(2));
    });

    it("forgets a removed chat and leads away from it when it is open", async () => {
        const page = renderSync(`/chats/${chatId}`);
        await waitFor(() => expect(lists).toBe(1));

        emitLive("ChatRemoved", otherChat);
        expect(screen.queryByText("Чат видалено або Вас із нього вилучено.")).not.toBeInTheDocument();
        expect(page.queryClient.getQueryData(chatKeys.thread(chatId))).toBeDefined();

        emitLive("ChatRemoved", chatId);
        expect(await screen.findByText("Чат видалено або Вас із нього вилучено.")).toBeInTheDocument();
        expect(page.queryClient.getQueryData(chatKeys.thread(chatId))).toBeUndefined();
        expect(page.queryClient.getQueryData(chatKeys.details(chatId))).toBeUndefined();
        expect(await navigatedTo()).toBe("/chats");
    });

    it("catches every loaded conversation up after a reconnect", async () => {
        const fetched = mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage([makeMessage(2, { text: "Пропущене" })]));
        const page = renderSync();
        await waitFor(() => expect(lists).toBe(1));

        reconnectLive();

        await waitFor(() => expect(thread(page)).toEqual(["1:Повідомлення 1", "2:Пропущене"]));
        expect(fetched[0]?.path).toBe(`/api/v1/chats/${chatId}/messages`);
        expect(fetched[0]?.query.get("after")).toBe("1");
        await waitFor(() => expect(lists).toBe(2));
    });
});
