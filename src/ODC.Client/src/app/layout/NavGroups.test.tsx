import { act, fireEvent, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makeUser } from "@/test/factories";
import { renderPage } from "@/test/render";
import { NavGroups, type NavGroupsProps } from "./NavGroups";
import { navigationFor } from "./navigation";

/**
 * Renders the menu of a user at an address.
 * @param url The page the user is on.
 * @param props The props of the menu besides the sections.
 * @param permissions The user's permissions (all by default).
 * @returns The rendered page.
 */
function renderMenu(url: string, props: Partial<NavGroupsProps> = {}, permissions?: string[]) {
    const groups = navigationFor(makeUser(permissions ? { permissions } : {})).groups;
    return renderPage(
        <nav aria-label="Меню">
            <NavGroups groups={groups} {...props} />
        </nav>,
        { path: "*", url },
    );
}

/**
 * The header button of a section.
 * @param name The section's name.
 * @returns The button.
 */
function header(name: string): HTMLElement {
    return screen.getByRole("button", { name: new RegExp(`^${name}`, "u") });
}

/**
 * The folding body of a section.
 * @param name The section's name.
 * @returns The element.
 */
function body(name: string): HTMLElement {
    return document.getElementById(header(name).getAttribute("aria-controls") ?? "") as HTMLElement;
}

describe("NavGroups", () => {
    it("opens the section of the current page and folds the others", () => {
        renderMenu("/chats/7");

        expect(header("Спілкування")).toHaveAttribute("aria-expanded", "true");
        expect(header("Спілкування")).toHaveAttribute("data-current");
        expect(header("Документообіг")).toHaveAttribute("aria-expanded", "false");
        expect(header("Документообіг")).not.toHaveAttribute("data-current");
        expect(body("Спілкування")).not.toHaveAttribute("inert");
        expect(body("Документообіг")).toHaveAttribute("inert");
        expect(within(body("Спілкування")).getByRole("link", { name: "Чати" })).toHaveAttribute("href", "/chats");
    });

    it("opens the section of a subpage of the administration", () => {
        renderMenu("/admin/users");
        expect(header("Організація")).toHaveAttribute("aria-expanded", "true");
    });

    it.each(["/notifications", "/profile", "/profile/security", "/"])(
        "leaves the open section alone on %s, which belongs to none",
        async (url) => {
            const page = renderMenu("/structure");

            await act(() => page.router.navigate(url));
            expect(header("Організація")).toHaveAttribute("aria-expanded", "true");
            expect(header("Організація")).not.toHaveAttribute("data-current");
            expect(header("Документообіг")).toHaveAttribute("aria-expanded", "false");

            await act(() => page.router.navigate("/documents"));
            expect(header("Документообіг")).toHaveAttribute("aria-expanded", "true");
            expect(header("Організація")).toHaveAttribute("aria-expanded", "false");
        },
    );

    it("keeps the section the user opened or folded when a page outside the sections follows", async () => {
        const page = renderMenu("/documents");

        await page.user.click(header("Спілкування"));
        await act(() => page.router.navigate("/notifications"));
        expect(header("Спілкування")).toHaveAttribute("aria-expanded", "true");

        await page.user.click(header("Спілкування"));
        await act(() => page.router.navigate("/profile"));
        for (const name of ["Документообіг", "Спілкування", "Організація"]) {
            expect(header(name)).toHaveAttribute("aria-expanded", "false");
        }
    });

    it.each(["/", "/notifications"])("opens the first section when the visit begins at %s, which belongs to none", (url) => {
        renderMenu(url);

        expect(header("Документообіг")).toHaveAttribute("aria-expanded", "true");
        expect(header("Документообіг")).not.toHaveAttribute("data-current");
        expect(header("Спілкування")).toHaveAttribute("aria-expanded", "false");
    });

    it("shows the manual as a plain link and leaves the profile to the user's card", () => {
        renderMenu("/documents");

        expect(screen.getByRole("link", { name: "Довідка" })).toHaveAttribute("href", "/help");
        expect(screen.queryByRole("link", { name: "Профіль" })).not.toBeInTheDocument();
    });

    it("opens another section and folds the open one, and folds a section that is clicked again", async () => {
        const page = renderMenu("/documents");

        await page.user.click(header("Організація"));
        expect(header("Організація")).toHaveAttribute("aria-expanded", "true");
        expect(header("Документообіг")).toHaveAttribute("aria-expanded", "false");

        await page.user.click(header("Організація"));
        expect(header("Організація")).toHaveAttribute("aria-expanded", "false");
        expect(header("Документообіг")).toHaveAttribute("aria-expanded", "false");
    });

    it("lets the page open its own section again after the user went elsewhere", async () => {
        const page = renderMenu("/documents");

        await page.user.click(header("Спілкування"));
        expect(header("Спілкування")).toHaveAttribute("aria-expanded", "true");
        await act(() => page.router.navigate("/structure"));

        expect(header("Організація")).toHaveAttribute("aria-expanded", "true");
        expect(header("Спілкування")).toHaveAttribute("aria-expanded", "false");
    });

    it("shows a section with one entry as that entry", () => {
        // Whoever only signs files sees one entry of the documents' section.
        renderMenu("/", {}, [Permissions.signingUse]);

        expect(screen.queryByRole("button", { name: /^Документообіг/u })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Підписати файл" })).toHaveAttribute("href", "/signing");
        expect(screen.queryByRole("link", { name: "Документи" })).not.toBeInTheDocument();
    });

    it("sums the unread counts of a folded section and shows them on the entry of an open one", () => {
        renderMenu("/documents", { counts: { "/chats": 3, "/news": 4 } });

        expect(within(header("Спілкування")).getByLabelText("Непрочитаних: 7")).toHaveTextContent("7");
        expect(within(header("Документообіг")).queryByLabelText(/Непрочитаних/u)).not.toBeInTheDocument();
    });

    it("caps a large count and moves it from the header to the entry when the section is open", () => {
        renderMenu("/chats", { counts: { "/chats": 150 } });

        expect(within(header("Спілкування")).queryByLabelText(/Непрочитаних/u)).not.toBeInTheDocument();
        expect(within(body("Спілкування")).getByLabelText("Непрочитаних: 150")).toHaveTextContent("99+");
    });

    it("caps the count of a folded section at 99+", () => {
        renderMenu("/documents", { counts: { "/chats": 150 } });

        expect(within(header("Спілкування")).getByLabelText("Непрочитаних: 150")).toHaveTextContent("99+");
    });

    it("names a section beside its icon, like an entry (the collapsed rail shows no labels)", () => {
        const onHint = vi.fn();
        renderMenu("/documents", { onHint });

        fireEvent.mouseEnter(header("Спілкування"));
        expect(onHint).toHaveBeenLastCalledWith(expect.anything(), "Спілкування");
        fireEvent.focus(header("Організація"));
        expect(onHint).toHaveBeenLastCalledWith(expect.anything(), "Організація");
    });

    it("reports a chosen link and the hint of an entry", async () => {
        const onNavigate = vi.fn();
        const onHint = vi.fn();
        const page = renderMenu("/documents", { onNavigate, onHint });

        fireEvent.mouseEnter(screen.getByRole("link", { name: "Підписати файл" }));
        expect(onHint).toHaveBeenCalledWith(expect.anything(), "Підписати файл");
        await page.user.click(screen.getByRole("link", { name: "Підписати файл" }));

        expect(onNavigate).toHaveBeenCalledTimes(1);
    });
});
