import { afterEach, describe, expect, it } from "vitest";
import { forgetSignedOut } from "@/shared/session/session";
import { createTestQueryClient } from "@/test/render";
import { draftOf, forgetDrafts, keepDraft } from "./messageDrafts";

afterEach(forgetDrafts);

describe("messageDrafts", () => {
    it("keeps the latest text of every person and chat apart", () => {
        keepDraft("ivan", "chat-1", "<p>Перший</p>");
        keepDraft("ivan", "chat-1", "<p>Другий</p>");
        keepDraft("ivan", "chat-2", "<p>Інший чат</p>");

        expect(draftOf("ivan", "chat-1")).toBe("<p>Другий</p>");
        expect(draftOf("ivan", "chat-2")).toBe("<p>Інший чат</p>");
        expect(draftOf("maria", "chat-1")).toBe("");
    });

    it("forgets a draft that became empty and leaves the others", () => {
        keepDraft("ivan", "chat-1", "<p>Перший</p>");
        keepDraft("ivan", "chat-2", "<p>Інший чат</p>");

        keepDraft("ivan", "chat-1", "");

        expect(draftOf("ivan", "chat-1")).toBe("");
        expect(draftOf("ivan", "chat-2")).toBe("<p>Інший чат</p>");
    });

    it("writes nothing to the browser's storage", () => {
        keepDraft("ivan", "chat-1", "<p>Таємне</p>");

        expect(JSON.stringify({ ...window.localStorage })).not.toContain("Таємне");
        expect(JSON.stringify({ ...window.sessionStorage })).not.toContain("Таємне");
    });

    it("is emptied when the sign-in ends", () => {
        keepDraft("ivan", "chat-1", "<p>Перший</p>");

        forgetSignedOut(createTestQueryClient());

        expect(draftOf("ivan", "chat-1")).toBe("");
    });
});
