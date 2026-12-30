import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { OpenNotificationPage } from "./OpenNotificationPage";

/** The notification the message was about. */
const notification: Schemas["NotificationDto"] = {
    id: "n-1",
    kind: "DocumentToSign",
    actor: null,
    entityId: "doc-1",
    subject: "Наказ № 12",
    preview: null,
    code: null,
    link: "/documents/doc-1",
    count: 1,
    createdAt: "2026-11-09T08:00:00Z",
    readAt: null,
    organizationId: "00000000-0000-7000-8000-0000000000f1",
    organizationCode: "ORG",
};

describe("OpenNotificationPage", () => {
    it("marks the notification read and opens its item in its own place", async () => {
        mockApi("get", "/api/v1/notifications/{id}", notification);
        const marks = mockApi("put", "/api/v1/notifications/{id}/read");
        const { router } = renderPage(<OpenNotificationPage />, { path: "/notifications/open/:id", url: "/notifications/open/n-1" });

        await waitFor(() => expect(router.state.location.pathname).toBe("/documents/doc-1"));
        expect(router.state.historyAction).toBe("REPLACE");
        await waitFor(() => expect(marks).toHaveLength(1));
    });

    it("says that the notification is not there", async () => {
        mockApi("get", "/api/v1/notifications/{id}", problem(404, "not_found", "Не знайдено."));
        renderPage(<OpenNotificationPage />, { path: "/notifications/open/:id", url: "/notifications/open/n-2" });

        expect(await screen.findByRole("heading", { name: "Сповіщення не знайдено" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Усі сповіщення" })).toHaveAttribute("href", "/notifications");
    });

    it("does not say so of a limit of requests, and offers another try (R11-E03)", async () => {
        let busy = true;
        mockApi("get", "/api/v1/notifications/{id}", () => (busy ? problem(429, "too_many_requests", "Забагато запитів.") : json(notification)));
        mockApi("put", "/api/v1/notifications/{id}/read");
        const { router, user } = renderPage(<OpenNotificationPage />, { path: "/notifications/open/:id", url: "/notifications/open/n-1" });

        expect(await screen.findByRole("heading", { name: "Не вдалося завантажити сторінку" })).toBeInTheDocument();
        expect(await screen.findByText("Забагато запитів.")).toBeInTheDocument();
        expect(screen.queryByText("Сповіщення не знайдено")).not.toBeInTheDocument();

        busy = false;
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        await waitFor(() => expect(router.state.location.pathname).toBe("/documents/doc-1"));
    });
});
