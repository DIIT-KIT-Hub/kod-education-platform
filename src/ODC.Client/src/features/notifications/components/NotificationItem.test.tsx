import { screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { makeAuthContext, makeOrganization, makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { NotificationItem } from "./NotificationItem";

/**
 * A notification as the server returns it.
 * @param overrides Changed fields.
 * @returns The notification.
 */
function makeNotification(overrides: Partial<Schemas["NotificationDto"]> = {}): Schemas["NotificationDto"] {
    return {
        id: "n-1",
        kind: "DocumentToSign",
        actor: makeUserRef({ fullName: "Коваленко Марія" }),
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
        ...overrides,
    };
}

/**
 * Renders one item in a list.
 * @param notification The notification.
 * @param props The item's other props.
 * @param props.actions Whether the row buttons show.
 * @param props.onOpen Called after it was opened.
 * @returns The rendered page.
 */
function renderItem(notification: Schemas["NotificationDto"], props: { actions?: boolean; onOpen?: () => void } = {}) {
    const page = renderPage(
        <ul>
            <NotificationItem notification={notification} {...props} />
        </ul>,
        {
            path: "/notifications",
            routes: [
                { path: "/documents/:id", element: <p>document</p> },
                { path: "/news/:slug", element: <p>article</p> },
            ],
        },
    );
    page.queryClient.setQueryData(authContextQuery.queryKey, {
        ...makeAuthContext(),
        organizations: [
            makeOrganization(),
            makeOrganization({ id: "f", code: "FUND", name: "Благодійний фонд", shortName: null, access: "Guest" }),
        ],
    });
    return page;
}

afterEach(() => {
    vi.restoreAllMocks();
});

describe("NotificationItem", () => {
    it.each([
        ["NewsReply", "Відповідь на Ваш коментар"],
        ["DocumentSigned", "Документ підписали всі підписанти"],
        ["DocumentRejected", "Документ відхилено"],
        ["DocumentToApprove", "Документ очікує Вашого погодження"],
        ["DocumentToAcknowledge", "Ознайомтеся з документом"],
        ["DocumentForInformation", "Документ надіслано Вам до відома"],
        ["DocumentApproved", "Документ погоджено"],
        ["DocumentAnnulled", "Документ анульовано"],
        ["TicketCreated", "Нове звернення до підтримки"],
        ["TicketReply", "Нова відповідь у зверненні до підтримки"],
        ["TicketAssigned", "Вам призначено звернення до підтримки"],
    ] as const)("shows the title of a %s notification", (kind, title) => {
        renderItem(makeNotification({ kind }));

        expect(screen.getByText(title)).toBeInTheDocument();
    });

    it("titles a chat notification by its count and a state change by the new state", () => {
        renderItem(makeNotification({ kind: "ChatMessage", count: 3 }));
        renderItem(makeNotification({ id: "n-2", kind: "TicketStatusChanged", code: "Resolved" }));

        expect(screen.getByText("Нові повідомлення: 3")).toBeInTheDocument();
        expect(screen.getByText("Статус звернення до підтримки: Вирішено")).toBeInTheDocument();
    });

    it("titles the comments of a document by their count", () => {
        renderItem(makeNotification({ kind: "DocumentComment", count: 1 }));
        renderItem(makeNotification({ id: "n-2", kind: "DocumentComment", count: 4 }));

        expect(screen.getByText("Новий коментар до документа")).toBeInTheDocument();
        expect(screen.getByText("Нові коментарі до документа: 4")).toBeInTheDocument();
    });

    it("shows the actor with the preview and no unread mark for a read item", () => {
        renderItem(makeNotification({ kind: "ChatMessage", preview: "Привіт усім", readAt: "2026-11-09T09:00:00Z" }));

        expect(screen.getByText("Коваленко Марія:")).toBeInTheDocument();
        expect(screen.getByText("Привіт усім")).toBeInTheDocument();
        expect(screen.queryByLabelText("Непрочитане")).not.toBeInTheDocument();
    });

    it("shows a notification without an actor and a preview", () => {
        renderItem(makeNotification({ actor: null }));

        expect(screen.getByText("Документ очікує Вашого підпису")).toBeInTheDocument();
        expect(screen.getByText("Наказ № 12")).toBeInTheDocument();
        expect(screen.getByLabelText("Непрочитане")).toBeInTheDocument();
    });

    it("has no row buttons in the panel", () => {
        renderItem(makeNotification());

        expect(screen.queryByRole("button", { name: "Видалити сповіщення" })).not.toBeInTheDocument();
    });

    it("marks it read, tells the panel and opens its page", async () => {
        const read = mockApi("put", "/api/v1/notifications/{id}/read");
        const onOpen = vi.fn();
        const { user } = renderItem(makeNotification(), { onOpen });

        await user.click(screen.getByRole("button", { name: /Документ очікує Вашого підпису/ }));

        expect(await screen.findByText("document")).toBeInTheDocument();
        expect(onOpen).toHaveBeenCalledOnce();
        expect(read[0]?.path).toBe("/api/v1/notifications/n-1/read");
        expect(read[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("opens the page even when marking it read fails", async () => {
        mockApi("put", "/api/v1/notifications/{id}/read", () => problem(500, "error", "Збій."));
        const { user } = renderItem(makeNotification());

        await user.click(screen.getByRole("button", { name: /Документ очікує Вашого підпису/ }));

        expect(await screen.findByText("document")).toBeInTheDocument();
    });

    it("names the organization of an item from another one, marks it read there and opens that organization", async () => {
        const assign = vi.spyOn(window.location, "assign").mockImplementation(() => undefined);
        const read = mockApi("put", "/o/FUND/api/v1/notifications/{id}/read" as never);
        const { user } = renderItem(makeNotification({ organizationCode: "FUND" }));

        expect(await screen.findByText("Благодійний фонд · Наказ № 12")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /Документ очікує Вашого підпису/ }));

        await waitFor(() => expect(assign).toHaveBeenCalledWith("/o/FUND/documents/doc-1"));
        expect(read[0]?.path).toBe("/o/FUND/api/v1/notifications/n-1/read");
    });

    it("opens a reply under a news in the organization of the page, though its notification is kept in another one", async () => {
        const assign = vi.spyOn(window.location, "assign").mockImplementation(() => undefined);
        const read = mockApi("put", "/o/FUND/api/v1/notifications/{id}/read" as never);
        const { user, queryClient } = renderItem(
            makeNotification({ kind: "NewsReply", organizationCode: "FUND", subject: "Планові роботи", link: "/news/roboty#comment-1" }),
        );
        const invalidate = vi.spyOn(queryClient, "invalidateQueries");

        // The news belong to no organization, so none is named.
        expect(screen.getByText("Планові роботи")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /Відповідь на Ваш коментар/ }));

        expect(await screen.findByText("article")).toBeInTheDocument();
        expect(assign).not.toHaveBeenCalled();
        expect(read[0]?.path).toBe("/o/FUND/api/v1/notifications/n-1/read");
        await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: ["notifications"] }));
    });

    it("opens an item of another organization that was read already without marking it", async () => {
        const assign = vi.spyOn(window.location, "assign").mockImplementation(() => undefined);
        const { user } = renderItem(makeNotification({ organizationCode: "FUND", readAt: "2026-11-09T09:00:00Z" }));

        await user.click(screen.getByRole("button", { name: /Документ очікує Вашого підпису/ }));

        expect(assign).toHaveBeenCalledWith("/o/FUND/documents/doc-1");
    });

    it("marks an item of another organization read through that organization's address", async () => {
        const read = mockApi("put", "/o/FUND/api/v1/notifications/{id}/read" as never);
        const { user } = renderItem(makeNotification({ organizationCode: "FUND" }), { actions: true });

        await user.click(screen.getByRole("button", { name: "Позначити прочитаним" }));

        await waitFor(() => expect(read[0]?.path).toBe("/o/FUND/api/v1/notifications/n-1/read"));
    });

    it("deletes an item of another organization through that organization's address", async () => {
        const removed = mockApi("delete", "/o/FUND/api/v1/notifications/{id}" as never);
        const { user } = renderItem(makeNotification({ organizationCode: "FUND" }), { actions: true });

        await user.click(screen.getByRole("button", { name: "Видалити сповіщення" }));

        await waitFor(() => expect(removed[0]?.path).toBe("/o/FUND/api/v1/notifications/n-1"));
        expect(removed[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("hides the mark-read button of a read item", () => {
        renderItem(makeNotification({ readAt: "2026-11-09T09:00:00Z" }), { actions: true });

        expect(screen.queryByRole("button", { name: "Позначити прочитаним" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Видалити сповіщення" })).toBeInTheDocument();
    });

    it("reloads the lists after a change and toasts the server's message when it fails", async () => {
        mockApi("put", "/api/v1/notifications/{id}/read", () => problem(500, "error", "Сервер недоступний."));
        const { user, queryClient } = renderItem(makeNotification(), { actions: true });
        const invalidate = vi.spyOn(queryClient, "invalidateQueries");

        await user.click(screen.getByRole("button", { name: "Позначити прочитаним" }));

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
        expect(invalidate).not.toHaveBeenCalled();
    });

    it("invalidates the notification queries after a deletion", async () => {
        mockApi("delete", "/api/v1/notifications/{id}");
        const { user, queryClient } = renderItem(makeNotification(), { actions: true });
        const invalidate = vi.spyOn(queryClient, "invalidateQueries");

        await user.click(screen.getByRole("button", { name: "Видалити сповіщення" }));

        await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: ["notifications"] }));
    });
});
