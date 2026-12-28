import type { QueryClient } from "@tanstack/react-query";
import { screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { organizationBase } from "@/shared/api/organization";
import { disconnectLive } from "@/shared/realtime/live";
import { watchIdentity } from "@/shared/session/identity";
import { sessionChannel } from "@/shared/session/sessionWatch";
import { makeAuthContext, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import {
    forgetNewRecoveryCodes,
    keepNewRecoveryCodes,
    newRecoveryCodes,
    newRecoveryCodesPath,
    securityPath,
} from "@/features/profile/lib/newRecoveryCodes";
import { NewRecoveryCodesPage } from "./NewRecoveryCodesPage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/** The person who made the codes. */
const person = makeUser();

/** Somebody else, who signs in in another tab of this browser. */
const stranger = makeUser({ id: "00000000-0000-7000-8000-0000000000ff" });

/**
 * Another tab of the browser in which somebody else signed in, and the watch that would load this page anew for them
 * (`main.tsx` starts it in the application).
 * @param queryClient The query client of the page.
 * @returns The questions the watch asked the server, the departures, the message of the other tab and the end of both.
 */
function strangerElsewhere(queryClient: QueryClient) {
    const questions = mockApi("get", "/api/v1/auth/context", makeAuthContext(stranger));
    const leave = vi.fn();
    const stop = watchIdentity(queryClient, leave);
    const tab = new BroadcastChannel(sessionChannel);
    return {
        questions,
        leave,
        /**
         * Tells the page whose sign-in the browser has now, and gives the watch the time to ask the server and to leave.
         */
        tell: async () => {
            tab.postMessage({ userId: stranger.id });
            await new Promise((resolve) => setTimeout(resolve, 300));
        },
        /**
         * Ends the watch and closes the other tab.
         */
        end: () => {
            stop();
            tab.close();
        },
    };
}

/**
 * Renders the page with codes a card of the profile has just made.
 * @param codes The codes; none for a page opened by its address.
 * @returns The rendered page.
 */
function renderCodes(codes?: readonly string[]) {
    if (codes) {
        keepNewRecoveryCodes(codes);
    }

    return renderPage(<NewRecoveryCodesPage />, { path: newRecoveryCodesPath, user: person });
}

afterEach(() => {
    forgetNewRecoveryCodes();
    vi.mocked(disconnectLive).mockClear();
});

describe("NewRecoveryCodesPage (review R6-C05)", () => {
    it("shows the codes once, with what becomes of the former ones", async () => {
        renderCodes(["AAAA-1111", "BBBB-2222"]);

        expect(await screen.findByRole("heading", { name: "Нові резервні коди" })).toBeInTheDocument();
        const items = within(screen.getByRole("main")).getAllByRole("listitem");
        expect(items.map((item) => item.textContent)).toEqual(["AAAA-1111", "BBBB-2222"]);
        expect(screen.getByText("Збережіть нові коди зараз: вдруге їх не буде показано.")).toBeInTheDocument();
        expect(
            screen.getByText("Попередні коди вже не діють. Нові залишаться на цій сторінці, доки Ви не повернетеся до профілю."),
        ).toBeInTheDocument();
        expect(document.title).toContain("Нові резервні коди");
    });

    it("copies all codes, one per line", async () => {
        const { user } = renderCodes(["AAAA-1111", "BBBB-2222"]);

        await user.click(await screen.findByRole("button", { name: "Скопіювати коди" }));

        expect(await screen.findByText("Скопійовано")).toBeInTheDocument();
        await expect(navigator.clipboard.readText()).resolves.toBe("AAAA-1111\nBBBB-2222");
    });

    it("leads to the security settings when there are no codes: loaded again, or opened by its address", async () => {
        renderCodes();

        expect(await navigatedTo()).toBe(securityPath);
        expect(screen.queryByRole("heading", { name: "Нові резервні коди" })).not.toBeInTheDocument();
    });

    it("forgets the codes once the page is left, so going back to it shows none", async () => {
        const { unmount } = renderCodes(["AAAA-1111"]);
        await screen.findByText("AAAA-1111");
        expect(newRecoveryCodes()).toEqual(["AAAA-1111"]);

        unmount();

        expect(newRecoveryCodes()).toBeNull();
    });

    it("ends the live connection the shell left behind: its question about the sign-in would lead away from the codes", async () => {
        renderCodes(["AAAA-1111"]);
        await screen.findByText("AAAA-1111");

        expect(disconnectLive).toHaveBeenCalledOnce();
    });

    it("holds the tab while somebody signs in in another one: the codes are shown only once", async () => {
        const { queryClient, unmount } = renderCodes(["AAAA-1111"]);
        await screen.findByText("AAAA-1111");
        const elsewhere = strangerElsewhere(queryClient);

        await elsewhere.tell();

        expect(elsewhere.questions).toHaveLength(0);
        expect(elsewhere.leave).not.toHaveBeenCalled();
        expect(screen.getByText("AAAA-1111")).toBeInTheDocument();

        // The codes are what held the tab: without them the same message loads the page anew for whoever is signed in.
        unmount();
        await elsewhere.tell();
        await waitFor(() => expect(elsewhere.leave).toHaveBeenCalledExactlyOnceWith(stranger.id));
        elsewhere.end();
    });

    it("goes back to the security settings inside the application for the person the codes belong to", async () => {
        const context = mockApi("get", "/api/v1/auth/context", makeAuthContext(person));
        const replace = vi.spyOn(window.location, "replace").mockImplementation(() => undefined);
        const { user } = renderCodes(["AAAA-1111"]);

        await user.click(await screen.findByRole("button", { name: "Повернутися до профілю" }));

        expect(await navigatedTo()).toBe(securityPath);
        expect(context).toHaveLength(1);
        expect(replace).not.toHaveBeenCalled();
        expect(screen.queryByText("AAAA-1111")).not.toBeInTheDocument();
        expect(newRecoveryCodes()).toBeNull();
        replace.mockRestore();
    });

    it("loads the cabinet anew when somebody else is signed in by then", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(stranger));
        const replace = vi.spyOn(window.location, "replace").mockImplementation(() => undefined);
        const { user, router } = renderCodes(["AAAA-1111"]);

        await user.click(await screen.findByRole("button", { name: "Повернутися до профілю" }));

        await waitFor(() => expect(replace).toHaveBeenCalledExactlyOnceWith(`${organizationBase}${securityPath}`));
        // Nothing of the stranger's profile is opened in this page: the application starts anew for them.
        expect(router.state.location.pathname).toBe(newRecoveryCodesPath);
        replace.mockRestore();
    });

    it("loads the cabinet anew when nobody is signed in by then: the sign-in page leads back", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const replace = vi.spyOn(window.location, "replace").mockImplementation(() => undefined);
        const { user, router } = renderCodes(["AAAA-1111"]);

        await user.click(await screen.findByRole("button", { name: "Повернутися до профілю" }));

        await waitFor(() => expect(replace).toHaveBeenCalledExactlyOnceWith(`${organizationBase}${securityPath}`));
        expect(router.state.location.pathname).toBe(newRecoveryCodesPath);
        replace.mockRestore();
    });

    it("keeps the codes in sight for another try when the server does not answer", async () => {
        let up = false;
        mockApi("get", "/api/v1/auth/context", () =>
            up ? Response.json(makeAuthContext(person)) : problem(503, "unavailable", "Сервер перезапускається."),
        );
        const { user, router } = renderCodes(["AAAA-1111"]);

        await user.click(await screen.findByRole("button", { name: "Повернутися до профілю" }));
        expect(await screen.findByText("Сервер перезапускається.")).toBeInTheDocument();
        expect(screen.getByText("AAAA-1111")).toBeInTheDocument();
        expect(router.state.location.pathname).toBe(newRecoveryCodesPath);

        up = true;
        await waitFor(() => expect(screen.getByRole("button", { name: "Повернутися до профілю" })).not.toHaveAttribute("aria-disabled"));
        await user.click(screen.getByRole("button", { name: "Повернутися до профілю" }));
        expect(await navigatedTo()).toBe(securityPath);
    });
});
