import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { ActiveSessionsCard } from "./ActiveSessionsCard";

/** The sign-in of the test's browser. */
const current: Schemas["ActiveSessionDto"] = {
    id: "s-1",
    isCurrent: true,
    isPersistent: false,
    userAgent: "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36",
    ipAddress: "192.0.2.10",
    createdAt: "2026-12-23T08:00:00Z",
    lastActivityAt: "2026-12-23T09:00:00Z",
    expiresAt: "2026-12-23T10:00:00Z",
    absoluteExpiresAt: "2026-12-23T20:00:00Z",
    isDeviceBound: false,
    canEnd: false,
    freshUntil: null,
};

/** The sign-in of another browser. */
const other: Schemas["ActiveSessionDto"] = {
    ...current,
    id: "s-2",
    isCurrent: false,
    userAgent: "Mozilla/5.0 (X11; Linux x86_64; rv:146.0) Gecko/20100101 Firefox/146.0",
    ipAddress: "198.51.100.7",
    canEnd: true,
};

/**
 * Renders the card and opens the confirmation of the end of the other sign-in.
 * @returns The page and the confirmation dialog.
 */
async function askToEnd() {
    const page = renderPage(<ActiveSessionsCard />, { path: "/profile/security" });
    await page.user.click(await screen.findByRole("button", { name: "Завершити сеанс «Firefox, Linux»" }));
    const heading = await screen.findByRole("heading", { name: "Завершити сеанс «Firefox, Linux»?" });
    return { ...page, dialog: heading.closest("dialog") as HTMLElement };
}

describe("ActiveSessionsCard", () => {
    it("names the browser, the system and the address of each sign-in and offers no end of the current one", async () => {
        mockApi("get", "/api/v1/profile/sessions", [current, other, { ...other, id: "s-3", userAgent: null, ipAddress: null }]);
        renderPage(<ActiveSessionsCard />, { path: "/profile/security" });

        const mine = (await screen.findByText("Chrome, Windows")).closest("li") as HTMLElement;
        expect(within(mine).getByText("Цей пристрій")).toBeInTheDocument();
        expect(within(mine).getByText(/192\.0\.2\.10/)).toBeInTheDocument();
        expect(within(mine).queryByRole("button")).not.toBeInTheDocument();
        expect(screen.getByText(/198\.51\.100\.7/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Завершити сеанс «Невідомий браузер»" })).toBeInTheDocument();
    });

    it("offers no end of an earlier session in a browser new to the account and says until when", async () => {
        mockApi("get", "/api/v1/profile/sessions", [
            { ...current, freshUntil: "2026-12-24T08:00:00Z" },
            { ...other, canEnd: false },
            { ...other, id: "s-3", userAgent: null },
        ]);
        renderPage(<ActiveSessionsCard />, { path: "/profile/security" });

        const earlier = (await screen.findByText("Firefox, Linux")).closest("li") as HTMLElement;
        expect(within(earlier).getByText("Захищено")).toBeInTheDocument();
        expect(within(earlier).queryByRole("button")).not.toBeInTheDocument();
        expect(screen.getByText(/можна буде після 24\.12\.2026, 10:00/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Завершити сеанс «Невідомий браузер»" })).toBeInTheDocument();
    });

    it("shows ten sign-ins at a time", async () => {
        const others = Array.from({ length: 11 }, (_, index) => ({ ...other, id: `o-${index}` }));
        mockApi("get", "/api/v1/profile/sessions", [current, ...others]);
        const { user } = renderPage(<ActiveSessionsCard />, { path: "/profile/security" });

        await screen.findByText("Chrome, Windows");
        expect(screen.getAllByRole("listitem")).toHaveLength(10);
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getAllByRole("listitem")).toHaveLength(2);
        expect(screen.queryByText("Chrome, Windows")).not.toBeInTheDocument();
    });

    it("tells of a failed load once: in the card, not in a toast too", async () => {
        mockApi("get", "/api/v1/profile/sessions", () => problem(400, "validation", "Спробуйте пізніше."));
        renderPage(<ActiveSessionsCard />, { path: "/profile/security" });

        expect(await screen.findByText("Спробуйте пізніше.")).toBeInTheDocument();
        expect(screen.getAllByText("Спробуйте пізніше.")).toHaveLength(1);
    });

    it("tells which sign-in only its own device renews", async () => {
        mockApi("get", "/api/v1/profile/sessions", [{ ...current, isDeviceBound: true }, other]);
        renderPage(<ActiveSessionsCard />, { path: "/profile/security" });

        const mine = (await screen.findByText("Chrome, Windows")).closest("li") as HTMLElement;
        expect(within(mine).getByText(/Прив'язано до пристрою$/)).toBeInTheDocument();
        expect(screen.getAllByText(/Прив'язано до пристрою/)).toHaveLength(1);
    });

    it("ends another sign-in once the person has confirmed with a code and reads the list again", async () => {
        let confirmed = false;
        let ended = false;
        mockApi("get", "/api/v1/profile/sessions", () => json(ended ? [current] : [current, other]));
        const calls = mockApi("delete", "/api/v1/profile/sessions/{id}", () => {
            if (!confirmed) {
                return problem(403, "step_up_required", "Підтвердьте, що це Ви.");
            }

            ended = true;
            return new Response(null, { status: 204 });
        });
        mockApi("get", "/api/v1/profile/passkeys", []);
        mockApi("post", "/api/v1/auth/step-up", () => {
            confirmed = true;
            return new Response(null, { status: 204 });
        });
        const { user, dialog } = await askToEnd();

        await user.click(within(dialog).getByRole("button", { name: "Завершити сеанс" }));
        await user.type(await screen.findByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "123456");

        expect(await screen.findByText("Сеанс завершено")).toBeInTheDocument();
        expect(calls.map((call) => call.path)).toEqual(["/api/v1/profile/sessions/s-2", "/api/v1/profile/sessions/s-2"]);
        await waitFor(() => expect(screen.queryByText("Firefox, Linux")).not.toBeInTheDocument());
    });

    it("ends nothing when the confirmation is cancelled", async () => {
        mockApi("get", "/api/v1/profile/sessions", [current, other]);
        const calls = mockApi("delete", "/api/v1/profile/sessions/{id}");
        const { user, dialog } = await askToEnd();

        await user.click(within(dialog).getByRole("button", { name: "Скасувати" }));

        expect(calls).toHaveLength(0);
    });
});
