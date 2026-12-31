import { screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { NotFoundPage } from "./NotFoundPage";
import { RouteError } from "./RouteError";

afterEach(() => {
    vi.restoreAllMocks();
});

/**
 * Opens a route whose loader fails with the given error.
 * @param error What the loader throws.
 * @returns The page.
 */
function renderFailing(error: unknown) {
    return renderPage(<p>Початок</p>, {
        path: "/start",
        url: "/broken",
        routes: [
            {
                path: "/broken",
                loader: () => {
                    throw error;
                },
                element: <p>Сторінка</p>,
                errorElement: <RouteError />,
            },
        ],
    });
}

describe("NotFoundPage", () => {
    it("says the page is unknown, names the tab and leads home", () => {
        renderPage(<NotFoundPage />);

        expect(screen.getByText("Сторінку не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Можливо, посилання застаріло або сторінку перенесено.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "На головну" })).toHaveAttribute("href", "/");
        expect(document.title).toContain("Сторінку не знайдено");
    });
});

describe("RouteError", () => {
    it("tells a person without the permission whom to ask and leads home", async () => {
        const logged = vi.spyOn(console, "error").mockImplementation(() => undefined);
        renderFailing(new Response(null, { status: 403 }));

        expect(await screen.findByRole("heading", { level: 1, name: "У Вас немає доступу до цього розділу" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "На головну" })).toHaveAttribute("href", "/");
        expect(screen.queryByText("Сторінка")).not.toBeInTheDocument();
        expect(logged).not.toHaveBeenCalledWith(expect.objectContaining({ status: 403 }));
    });

    it("logs any other failure and offers to load the page again", async () => {
        const logged = vi.spyOn(console, "error").mockImplementation(() => undefined);
        const reload = vi.fn();
        vi.spyOn(window, "location", "get").mockReturnValue({ ...window.location, reload });
        const failure = new Error("Сервер недоступний");
        const page = renderFailing(failure);

        expect(await screen.findByText("Не вдалося завантажити сторінку")).toBeInTheDocument();
        expect(screen.getByText("Оновіть її або спробуйте пізніше.")).toBeInTheDocument();
        // The manual has no menu of the cabinet, so this is the way on without the network (R11-F06).
        expect(screen.getByRole("link", { name: "На головну" })).toHaveAttribute("href", "/");
        expect(logged).toHaveBeenCalledWith(failure);

        await page.user.click(screen.getByRole("button", { name: "Оновити" }));
        expect(reload).toHaveBeenCalledOnce();
    });
});
