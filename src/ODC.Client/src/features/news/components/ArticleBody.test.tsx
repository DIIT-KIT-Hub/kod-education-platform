import { screen, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { ArticleBody } from "./ArticleBody";

/** A text with an image, a gallery of two tiles and an image inside a link. */
const html = [
    "<h2>Подія</h2>",
    '<p>Вступ <a href="https://example.org">посилання</a></p>',
    '<img src="/media/a" alt="Перше фото">',
    '<div data-type="gallery"><img src="/media/b/thumb" data-full="/media/b" alt="Друге"><img src="/media/c/thumb" data-full="/media/c" alt="Третє"></div>',
    '<p><a href="/media/d"><img src="/media/d" alt="У посиланні"></a></p>',
].join("");

/**
 * Renders the text of an article.
 * @param body The HTML.
 * @returns The rendered page.
 */
function renderBody(body = html) {
    return renderPage(<ArticleBody html={body} />);
}

/** The browser's own currentSrc of images (happy-dom never loads images). */
const ownCurrentSrc = Object.getOwnPropertyDescriptor(HTMLImageElement.prototype, "currentSrc");

/**
 * Makes images report what a browser reports: the address of a loaded image, nothing for a lazy image that has not
 * been scrolled into view yet (the server marks every image of an article `loading="lazy"`).
 */
function emulateLoadedImages(): void {
    Object.defineProperty(HTMLImageElement.prototype, "currentSrc", {
        configurable: true,
        get(this: HTMLImageElement) {
            return this.getAttribute("loading") === "lazy" ? "" : this.src;
        },
    });
}

/**
 * The open viewer.
 * @returns The dialog element.
 */
function viewer(): HTMLElement {
    return screen.getByRole("dialog", { name: "Перегляд фото" });
}

/**
 * The image the viewer shows.
 * @returns The image.
 */
function shownImage(): HTMLImageElement {
    return viewer().querySelector("img") as HTMLImageElement;
}

/**
 * Swipes over the shown image with a finger.
 * @param user The user.
 * @param from Where the finger touches (client X).
 * @param to Where it leaves (client X).
 */
async function swipe(user: UserEvent, from: number, to: number) {
    const target = shownImage();
    await user.pointer([
        { keys: "[TouchA>]", target, coords: { clientX: from } },
        { pointerName: "TouchA", target, coords: { clientX: to } },
        { keys: "[/TouchA]", target, coords: { clientX: to } },
    ]);
}

describe("ArticleBody", () => {
    beforeAll(emulateLoadedImages);
    afterAll(() => {
        if (ownCurrentSrc) {
            Object.defineProperty(HTMLImageElement.prototype, "currentSrc", ownCurrentSrc);
        } else {
            delete (HTMLImageElement.prototype as { currentSrc?: string }).currentSrc;
        }
    });

    it("inserts the sanitized HTML of the server as it is", () => {
        renderBody();

        expect(screen.getByRole("heading", { name: "Подія" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "посилання" })).toHaveAttribute("href", "https://example.org");
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("opens a clicked image in the full-screen viewer and goes through every image of the text", async () => {
        const { user } = renderBody();

        await user.click(screen.getByAltText("Перше фото"));

        expect(viewer()).toHaveAttribute("open");
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/a");
        expect(shownImage()).toHaveAttribute("alt", "Перше фото");
        expect(within(viewer()).getByText("1 / 4")).toBeInTheDocument();

        // Gallery tiles show their full rendition.
        await user.click(within(viewer()).getByRole("button", { name: "Наступне фото" }));
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/b");
        expect(within(viewer()).getByText("2 / 4")).toBeInTheDocument();

        // Going back from the first wraps to the last.
        await user.click(within(viewer()).getByRole("button", { name: "Попереднє фото" }));
        await user.click(within(viewer()).getByRole("button", { name: "Попереднє фото" }));
        expect(within(viewer()).getByText("4 / 4")).toBeInTheDocument();
        await user.click(within(viewer()).getByRole("button", { name: "Наступне фото" }));
        expect(within(viewer()).getByText("1 / 4")).toBeInTheDocument();
    });

    it("opens a gallery tile at its full rendition", async () => {
        const { user } = renderBody();

        await user.click(screen.getByAltText("Третє"));

        expect(shownImage()).toHaveProperty("src", "https://localhost/media/c");
        expect(within(viewer()).getByText("3 / 4")).toBeInTheDocument();
    });

    it("shows a tile itself when its full rendition is not an image of the cabinet's media", async () => {
        const { user } = renderBody(
            '<div data-type="gallery"><img src="/media/e/thumb" data-full="https://example.org/media/e" alt="Чуже">' +
                '<img src="/media/f/thumb" data-full="javascript:alert(1)" alt="Скрипт"></div>',
        );

        await user.click(screen.getByAltText("Чуже"));
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/e/thumb");

        await user.click(within(viewer()).getByRole("button", { name: "Наступне фото" }));
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/f/thumb");
    });

    it("leaves an image inside a link to the link", async () => {
        const { user } = renderBody();

        await user.click(screen.getByAltText("У посиланні"));

        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("ignores clicks on the text", async () => {
        const { user } = renderBody();

        await user.click(screen.getByRole("heading", { name: "Подія" }));

        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("moves with the arrow keys", async () => {
        const { user } = renderBody();
        await user.click(screen.getByAltText("Перше фото"));

        // A browser's showModal focuses the first control of the dialog; the test stand-in does not.
        within(viewer()).getByRole("button", { name: "Закрити" }).focus();

        await user.keyboard("{ArrowRight}");
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/b");
        await user.keyboard("{ArrowLeft}{ArrowLeft}");
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/d");
        await user.keyboard("{Shift}");
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/d");
    });

    it("moves with a swipe longer than 50 pixels", async () => {
        const { user } = renderBody();
        await user.click(screen.getByAltText("Перше фото"));

        await swipe(user, 300, 200);
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/b");

        await swipe(user, 200, 300);
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/a");

        await swipe(user, 200, 230);
        expect(shownImage()).toHaveProperty("src", "https://localhost/media/a");
    });

    it("closes with the close button", async () => {
        const { user } = renderBody();
        await user.click(screen.getByAltText("Перше фото"));

        await user.click(within(viewer()).getByRole("button", { name: "Закрити" }));

        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("closes on a click on the backdrop but not on the image", async () => {
        const { user } = renderBody();
        await user.click(screen.getByAltText("Перше фото"));

        await user.click(shownImage());
        expect(viewer()).toBeInTheDocument();

        await user.click(viewer());
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("opens a lazy in-text image that has not loaded yet by its address", async () => {
        const { user } = renderBody(
            '<img src="/media/a" alt="Перше фото"><p>Довгий текст</p><img src="/media/far" alt="Далеке" loading="lazy">',
        );

        await user.click(screen.getByAltText("Перше фото"));
        await user.click(within(viewer()).getByRole("button", { name: "Наступне фото" }));

        expect(shownImage()).toHaveProperty("src", "https://localhost/media/far");
    });

    it("shows a single image without the counter and the arrows", async () => {
        const { user } = renderBody('<p>Текст</p><img src="/media/only" alt="Одне">');

        await user.click(screen.getByAltText("Одне"));

        expect(shownImage()).toHaveProperty("src", "https://localhost/media/only");
        expect(within(viewer()).queryByText("1 / 1")).not.toBeInTheDocument();
        expect(within(viewer()).queryByRole("button", { name: "Наступне фото" })).not.toBeInTheDocument();
        expect(within(viewer()).queryByRole("button", { name: "Попереднє фото" })).not.toBeInTheDocument();
    });
});
