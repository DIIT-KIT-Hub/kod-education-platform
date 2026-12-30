import { fireEvent, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makePage, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { NotificationPanel, NotificationTrigger } from "./NotificationPanel";

/** An unread notification. */
const notification: Schemas["NotificationDto"] = {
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
};

/**
 * Tells the panel that the browser opened it: happy-dom has no popovers.
 */
function openPanel(): void {
    fireEvent(screen.getByRole("dialog", { name: "Сповіщення", hidden: true }), Object.assign(new Event("toggle"), { newState: "open" }));
}

describe("NotificationPanel", () => {
    it("asks for the newest notifications only once it is open, and closes as one is opened", async () => {
        mockApi("get", "/api/v1/notifications/unread-count", { count: 1 });
        const asked = mockApi("get", "/api/v1/notifications", makePage([notification]));
        mockApi("put", "/api/v1/notifications/{id}/read");
        const hide = vi.spyOn(HTMLElement.prototype, "hidePopover");
        const { user } = renderPage(<NotificationPanel />);
        await screen.findByRole("button", { name: "Позначити всі прочитаними", hidden: true });
        expect(asked).toHaveLength(0);

        openPanel();
        await user.click(await screen.findByText("Наказ № 12"));

        expect(asked[0]?.query.get("PageSize")).toBe("8");
        expect(await navigatedTo()).toBe("/documents/doc-1");
        expect(hide).toHaveBeenCalled();
    });

    it("marks everything read and says when that failed", async () => {
        let unread = 2;
        mockApi("get", "/api/v1/notifications/unread-count", () => json({ count: unread }));
        let isDown = true;
        const marked = mockApi("put", "/api/v1/notifications/read", () => {
            if (isDown) {
                return problem(503, "organization_unavailable", "Організація тимчасово недоступна.");
            }

            unread = 0;
            return new Response(null, { status: 204 });
        });
        const { user } = renderPage(<NotificationPanel />);
        const markAll = await screen.findByRole("button", { name: "Позначити всі прочитаними", hidden: true });

        await user.click(markAll);
        expect(await screen.findByText("Організація тимчасово недоступна.")).toBeInTheDocument();
        isDown = false;
        await user.click(markAll);

        await waitFor(() => expect(markAll).not.toBeInTheDocument());
        expect(marked).toHaveLength(2);
    });

    it("says when there is nothing", async () => {
        mockApi("get", "/api/v1/notifications/unread-count", { count: 0 });
        mockApi("get", "/api/v1/notifications", makePage<Schemas["NotificationDto"]>([]));
        renderPage(<NotificationPanel />);

        openPanel();

        expect(await screen.findByText("Сповіщень немає")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Позначити всі прочитаними", hidden: true })).not.toBeInTheDocument();
    });
});

describe("NotificationTrigger", () => {
    it("names the unread ones, at most 99 in the badge, and tells the menu of a hover and a focus", async () => {
        mockApi("get", "/api/v1/notifications/unread-count", { count: 120 });
        const onHint = vi.fn();
        const { user } = renderPage(<NotificationTrigger variant="menu" onHint={onHint} />);
        const button = await screen.findByRole("button", { name: /непрочитаних: 120/ });
        expect(screen.getByText("99+")).toBeInTheDocument();

        await user.hover(button);
        expect(onHint).toHaveBeenLastCalledWith(expect.anything(), "Сповіщення");
        await user.tab();
        expect(button).toHaveFocus();
        expect(onHint.mock.calls.length).toBeGreaterThan(1);
    });

    it("is a plain bell with nothing unread", async () => {
        const counts = mockApi("get", "/api/v1/notifications/unread-count", { count: 0 });
        renderPage(<NotificationTrigger variant="icon" />);

        await waitFor(() => expect(counts).toHaveLength(1));
        expect(screen.getByRole("button", { name: "Сповіщення" })).toBeInTheDocument();
        expect(screen.queryByText("0")).not.toBeInTheDocument();
    });
});
