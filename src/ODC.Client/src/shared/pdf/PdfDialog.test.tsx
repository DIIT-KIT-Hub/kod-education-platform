import { act, fireEvent, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { PdfDialog } from "./PdfDialog";
import { PdfError, type DrawnPage, type PdfDocument, type PdfProblem } from "./pdfDocument";

/** The stand-in of pdf.js: the real one runs in the end-to-end tests. */
const opening = vi.hoisted(() => ({ open: (): Promise<unknown> => Promise.reject(new Error("not set")), calls: [] as unknown[][] }));

vi.mock("./pdfDocument", async (original) => ({
    ...(await original<typeof import("./pdfDocument")>()),
    openPdf: (...args: unknown[]) => {
        opening.calls.push(args);
        return opening.open();
    },
}));

/** The layout happy-dom does not compute: pages of 1000 pixels one under another in a window of 600. */
const pageStep = 1000;
const windowHeight = 600;

/** Where the window is scrolled to. */
let scrolled = 0;

/** What tells the viewer which pages are near its window; null until the viewer watches them. */
let observe: IntersectionObserverCallback | null = null;

/** The drawings the viewer asked for: the page, the width, the signal. */
let drawings: [number, number, AbortSignal][] = [];

/**
 * A drawn page.
 * @param text Its text.
 * @param complete Whether nothing of it is missing.
 * @returns The page.
 */
function drawn(text: string, complete = true): DrawnPage {
    const layer = document.createElement("div");
    layer.textContent = text;
    return { canvas: document.createElement("canvas"), text: layer, hasText: text !== "", complete, hidesLayers: false };
}

/**
 * An open file.
 * @param count How many A4 pages it has.
 * @param overrides What differs from a plain file.
 * @returns The file.
 */
function makeFile(count: number, overrides: Partial<PdfDocument> = {}): PdfDocument {
    return {
        pages: Array.from({ length: count }, () => ({ width: 600, height: 800 })),
        scripted: false,
        dynamicForm: false,
        layered: false,
        printOnly: false,
        attached: false,
        doubtful: false,
        draw: (number, width, signal) => {
            drawings.push([number, width, signal]);
            return Promise.resolve(drawn(`Текст сторінки ${number}`));
        },
        ...overrides,
    };
}

/**
 * Reports pages as near the window or far from it.
 * @param near Whether they are near.
 * @param numbers The page numbers.
 */
async function report(near: boolean, ...numbers: number[]): Promise<void> {
    // The pages are in the document a moment before the viewer starts to watch them.
    await waitFor(() => expect(observe).not.toBeNull());
    const entries = numbers.map((number) => ({ target: document.querySelector(`[data-page="${number}"]`), isIntersecting: near }));
    act(() => observe?.(entries as unknown as IntersectionObserverEntry[], {} as IntersectionObserver));
}

/**
 * Shows the window with a file.
 * @param file The file, or what opening it fails with.
 * @param load Gives the bytes.
 * @returns The user and the close handler.
 */
function show(file: PdfDocument | Error, load = vi.fn(() => Promise.resolve(new ArrayBuffer(4)))) {
    opening.open = () => (file instanceof Error ? Promise.reject(file) : Promise.resolve(file));
    const onClose = vi.fn();
    const { user } = renderPage(
        <PdfDialog open onClose={onClose} fileName="order.pdf" downloadUrl="/api/v1/documents/d1/file" load={load} />,
    );
    return { user, onClose, load };
}

/**
 * The scrolling window with the pages.
 * @returns The element.
 */
function stage(): HTMLElement {
    return screen.getByRole("region", { name: "Сторінки файлу order.pdf" });
}

/**
 * Scrolls the window as a person does.
 * @param top Where to.
 */
function scroll(top: number): void {
    scrolled = top;
    fireEvent.scroll(stage());
}

beforeEach(() => {
    scrolled = 0;
    observe = null;
    drawings = [];
    opening.calls = [];
    vi.stubGlobal(
        "ResizeObserver",
        class {
            constructor(private readonly callback: ResizeObserverCallback) {}
            observe() {
                this.callback([{ contentRect: { width: 480 } } as ResizeObserverEntry], this as unknown as ResizeObserver);
            }
            disconnect() {}
        },
    );
    vi.stubGlobal(
        "IntersectionObserver",
        class {
            constructor(callback: IntersectionObserverCallback) {
                observe = callback;
            }
            observe() {}
            disconnect() {}
        },
    );
    vi.spyOn(HTMLElement.prototype, "offsetTop", "get").mockImplementation(function (this: HTMLElement) {
        return this.dataset.page ? (Number(this.dataset.page) - 1) * pageStep + 16 : 0;
    });
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(pageStep - 16);
    Object.defineProperty(HTMLElement.prototype, "clientHeight", { configurable: true, get: () => windowHeight });
    Object.defineProperty(HTMLElement.prototype, "scrollTop", {
        configurable: true,
        get: () => scrolled,
        set(value: number) {
            const end = document.querySelectorAll("[data-page]").length * pageStep - windowHeight;
            scrolled = Math.min(Math.max(0, value), end);
        },
    });
});

afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
});

describe("PdfDialog", () => {
    it("reads nothing while it is closed", () => {
        const load = vi.fn(() => Promise.resolve(new ArrayBuffer(4)));
        renderPage(<PdfDialog open={false} onClose={vi.fn()} fileName="order.pdf" downloadUrl="/file" load={load} />);

        expect(load).not.toHaveBeenCalled();
    });

    it("shows the pages near the window, fitted into its width, with their text", async () => {
        show(makeFile(3));
        expect(screen.getByRole("dialog", { name: "order.pdf" })).toBeInTheDocument();
        expect(stage()).toHaveAttribute("aria-busy", "true");
        expect(stage()).toHaveFocus();

        expect(await screen.findByRole("group", { name: "Сторінка 3 з 3" })).toHaveStyle({ width: "480px", height: "640px" });
        expect(stage()).not.toHaveAttribute("aria-busy");
        expect(drawings).toEqual([]);

        await report(true, 1, 2);

        expect(await screen.findByText("Текст сторінки 2")).toBeInTheDocument();
        expect(drawings.map(([number, width]) => [number, width])).toEqual([
            [1, 480],
            [2, 480],
        ]);
        expect(document.querySelectorAll("canvas[aria-hidden=true]")).toHaveLength(2);
    });

    it("lets go of a page far from the window and stops its drawing", async () => {
        show(makeFile(2));
        await screen.findByRole("group", { name: "Сторінка 1 з 2" });
        await report(true, 1);
        expect(await screen.findByText("Текст сторінки 1")).toBeInTheDocument();
        const canvas = document.querySelector<HTMLCanvasElement>("canvas[aria-hidden=true]");
        expect(canvas?.width).toBeGreaterThan(0);

        await report(false, 1);

        expect(screen.queryByText("Текст сторінки 1")).not.toBeInTheDocument();
        // Its memory is given back at once, not when the browser collects garbage.
        expect(canvas?.width).toBe(0);
        expect(drawings[0]?.[2].aborted).toBe(true);
    });

    it("tells of a page without text and of a page that cannot be drawn", async () => {
        const draw = (number: number) => (number === 1 ? Promise.resolve(drawn("")) : Promise.reject(new Error("broken page")));
        show(makeFile(2, { draw }));
        await screen.findByRole("group", { name: "Сторінка 1 з 2" });
        await report(true, 1, 2);

        expect(await screen.findByText(/немає тексту, який можна прочитати вголос/)).toBeInTheDocument();
        expect(await screen.findByText("Не вдалося показати цю сторінку. Завантажте файл, щоб її прочитати.")).toBeInTheDocument();
    });

    it("names the pages of which something is missing, in short, and asks to check them before signing", async () => {
        const draw = (number: number) =>
            number === 6 ? Promise.reject(new Error("broken page")) : Promise.resolve(drawn("Текст", number === 1 || number === 3));
        show(makeFile(6, { draw }));
        await screen.findByRole("group", { name: "Сторінка 1 з 6" });

        await report(true, 1);
        expect(await screen.findByText("Текст")).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();

        await report(true, 2, 3, 4, 5, 6);
        expect(await screen.findByText(/Сторінки: 2, 4–6\./)).toHaveTextContent("завантажте файл і перевірте їх у своїй програмі");
        expect(screen.getByRole("alert")).toBeInTheDocument();
    });

    it("moves by the buttons and by a typed number, and follows the scrolling", async () => {
        const { user } = show(makeFile(3));
        await screen.findByRole("group", { name: "Сторінка 1 з 3" });
        const number = screen.getByRole("textbox", { name: "Номер сторінки" });
        const next = screen.getByRole("button", { name: "Наступна сторінка" });
        expect(number).toHaveValue("1");
        expect(screen.getByText("з 3")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Попередня сторінка" })).toBeDisabled();

        await user.click(next);
        expect(number).toHaveValue("2");
        expect(scrolled).toBe(1000);
        expect(screen.getByText("Сторінка 2 з 3")).toBeInTheDocument();

        // The scroll event of the move itself changes nothing; a person's own scrolling does.
        fireEvent.scroll(stage());
        expect(number).toHaveValue("2");
        scroll(0);
        expect(number).toHaveValue("1");
        scroll(1800);
        expect(number).toHaveValue("3");

        await user.clear(number);
        await user.type(number, "1{Enter}");
        expect(number).toHaveValue("1");
        expect(number).toHaveFocus();
        await user.clear(number);
        await user.type(number, "99{Enter}");
        expect(number).toHaveValue("3");
        await user.clear(number);
        await user.type(number, "два");
        await user.tab();
        expect(number).toHaveValue("3");
        expect(next).toBeDisabled();

        // The last button press leaves the keyboard on the pages, not on a button that went off.
        await user.click(screen.getByRole("button", { name: "Попередня сторінка" }));
        await user.click(screen.getByRole("button", { name: "Попередня сторінка" }));
        expect(number).toHaveValue("1");
        expect(stage()).toHaveFocus();
    });

    it("zooms, keeps the place being read and stops at the ends of the scale", async () => {
        const { user } = show(makeFile(3));
        await screen.findByRole("group", { name: "Сторінка 1 з 3" });
        await report(true, 1);
        scroll(1200);

        await user.click(screen.getByRole("button", { name: "Збільшити" }));

        expect(screen.getByText("125%")).toBeInTheDocument();
        expect(screen.getByRole("group", { name: "Сторінка 1 з 3" })).toHaveStyle({ width: "600px" });
        await waitFor(() => expect(drawings.at(-1)?.[1]).toBe(600));
        expect(scrolled).toBeCloseTo(1200);

        for (let step = 0; step < 4; step++) {
            await user.click(screen.getByRole("button", { name: "Збільшити" }));
        }
        expect(screen.getByText("400%")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Збільшити" })).toBeDisabled();
        expect(stage()).toHaveFocus();

        for (let step = 0; step < 7; step++) {
            await user.click(screen.getByRole("button", { name: "Зменшити" }));
        }
        expect(screen.getByText("50%")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Зменшити" })).toBeDisabled();
    });

    it("warns that the scripts do not run and that a dynamic form may show less", async () => {
        show(makeFile(1, { scripted: true, dynamicForm: true }));

        expect(await screen.findByText(/У файлі є сценарії. Кабінет їх не виконує/)).toBeInTheDocument();
        expect(screen.getByText(/динамічну форму \(XFA\)/)).toBeInTheDocument();
    });

    it.each<[string, Partial<PdfDocument>, RegExp]>([
        ["layers that are off", { layered: true }, /У файлі є вимкнені шари. Кабінет їх не показує/],
        ["what is only printed", { printOnly: true }, /Частину вмісту файлу видно лише на папері/],
        ["embedded files", { attached: true }, /У цей файл вкладено інші файли. Кабінет їх не показує, а підпис охоплює і їх/],
    ])("tells of %s (R3-C06)", async (_, found, text) => {
        show(makeFile(1, found));

        expect(await screen.findByText(text)).toBeInTheDocument();
        expect(screen.queryByText(/сценарії/)).not.toBeInTheDocument();
    });

    it("warns of layers as soon as a page has something a rule hides, without naming the page as not whole (R6-E06)", async () => {
        const draw = () => Promise.resolve({ ...drawn("Скан"), hidesLayers: true });
        show(makeFile(1, { draw }));
        await screen.findByRole("group", { name: "Сторінка 1 з 1" });
        expect(screen.queryByText(/вимкнені шари/)).not.toBeInTheDocument();

        await report(true, 1);

        expect(await screen.findByText(/У файлі є вимкнені шари. Кабінет їх не показує/)).toBeInTheDocument();
        expect(screen.queryByText(/Не вдалося показати весь вміст/)).not.toBeInTheDocument();
    });

    it("warns before signing of a file other programs may show differently, and still shows its pages", async () => {
        show(makeFile(1, { doubtful: true }));

        expect(await screen.findByRole("alert")).toHaveTextContent(/інші програми можуть показати його інакше\. Перед підписанням/);
        await report(true, 1);
        expect(await screen.findByText("Текст сторінки 1")).toBeInTheDocument();
    });

    it("warns of nothing in a plain file", async () => {
        show(makeFile(1));
        await report(true, 1);

        expect(await screen.findByText("Текст сторінки 1")).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        expect(screen.queryByText(/сценарії|шари|на папері|вкладено/)).not.toBeInTheDocument();
    });

    it.each<[PdfProblem, RegExp]>([
        ["changed", /Контрольна сума файлу не збігається/],
        ["password", /Файл захищено паролем/],
        ["broken", /Не вдалося прочитати цей PDF/],
        ["long", /понад 2000 сторінок/],
    ])("says why it does not show a file (%s) and leaves the download", async (problem, text) => {
        show(new PdfError(problem));

        expect(await screen.findByRole("alert")).toHaveTextContent(text);
        expect(screen.queryByRole("button", { name: "Спробувати ще раз" })).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Номер сторінки" })).toBeDisabled();
        expect(screen.getByRole("link", { name: "Завантажити" })).toHaveAttribute("href", "/api/v1/documents/d1/file");
    });

    it("offers another try after a failed load", async () => {
        const load = vi.fn(() => Promise.resolve(new ArrayBuffer(4)));
        const { user } = show(new PdfError("unavailable"), load);
        const again = await screen.findByRole("button", { name: "Спробувати ще раз" });
        expect(await screen.findByText("Не вдалося відкрити файл. Спробуйте ще раз.")).toBeInTheDocument();

        opening.open = () => Promise.resolve(makeFile(1));
        await user.click(again);

        expect(await screen.findByRole("group", { name: "Сторінка 1 з 1" })).toBeInTheDocument();
        expect(load).toHaveBeenCalledTimes(2);
        expect(stage()).toHaveFocus();
    });

    it("closes the file with the window and says nothing about what was cut off", async () => {
        const never = new Promise<ArrayBuffer>(() => undefined);
        const signals: AbortSignal[] = [];
        const view = renderPage(
            <PdfDialog
                open
                onClose={vi.fn()}
                fileName="order.pdf"
                downloadUrl="/file"
                load={(signal) => {
                    signals.push(signal);
                    return never;
                }}
            />,
        );

        view.unmount();

        expect(signals.map(({ aborted }) => aborted)).toEqual([true]);
        expect(opening.calls).toEqual([]);
    });
});
