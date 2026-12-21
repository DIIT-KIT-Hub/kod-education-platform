import { act, screen, waitFor, within } from "@testing-library/react";
import { Link } from "react-router";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { useUnsavedChanges } from "./unsavedChanges";

/**
 * A form that may hold unsaved changes.
 * @param props Whether it does.
 * @returns The form with a way out.
 */
function Form({ dirty }: { readonly dirty: boolean }) {
    useUnsavedChanges(() => dirty);
    return <Link to="/elsewhere">Піти</Link>;
}

/**
 * The question's dialog.
 * @returns The queries inside it.
 */
async function question() {
    const heading = await screen.findByRole("heading", { name: "Вийти без збереження?" });
    return within(heading.closest("dialog") as HTMLElement);
}

describe("useUnsavedChanges", () => {
    it("lets the person go when there is nothing to lose", async () => {
        const { user } = renderPage(<Form dirty={false} />, { path: "/form" });

        await user.click(screen.getByRole("link", { name: "Піти" }));

        expect(await navigatedTo()).toBe("/elsewhere");
    });

    it("asks first, stays when cancelled and leaves when confirmed", async () => {
        const { user } = renderPage(<Form dirty />, { path: "/form" });

        await user.click(screen.getByRole("link", { name: "Піти" }));
        await user.click((await question()).getByRole("button", { name: "Скасувати" }));
        await waitFor(() => expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument());
        expect(screen.getByRole("link", { name: "Піти" })).toBeInTheDocument();

        await user.click(screen.getByRole("link", { name: "Піти" }));
        await user.click((await question()).getByRole("button", { name: "Вийти без збереження" }));
        expect(await navigatedTo()).toBe("/elsewhere");
    });

    it("lets the browser ask before the tab closes only when something would be lost", () => {
        const clean = renderPage(<Form dirty={false} />, { path: "/form" });
        const first = new Event("beforeunload", { cancelable: true });
        act(() => void window.dispatchEvent(first));
        expect(first.defaultPrevented).toBe(false);
        clean.unmount();

        renderPage(<Form dirty />, { path: "/form" });
        const second = new Event("beforeunload", { cancelable: true });
        act(() => void window.dispatchEvent(second));
        expect(second.defaultPrevented).toBe(true);
    });
});
