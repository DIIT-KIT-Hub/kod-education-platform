import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { PdfError } from "@/shared/pdf/pdfDocument";
import { renderPage } from "@/test/render";
import { maxTableRows, maxTextBytes } from "./fileContent";
import { FilePreviewDialog } from "./FilePreviewDialog";

vi.mock("@/shared/pdf/pdfDocument", async (original) => ({
    ...(await original<typeof import("@/shared/pdf/pdfDocument")>()),
    openPdf: () => new Promise(() => undefined),
}));

/** The blobs an address was made of, and the addresses given back. */
let blobs: Blob[] = [];
let revoked: string[] = [];

beforeEach(() => {
    blobs = [];
    revoked = [];
    vi.spyOn(URL, "createObjectURL").mockImplementation((blob) => `blob:file-${blobs.push(blob as Blob)}`);
    vi.spyOn(URL, "revokeObjectURL").mockImplementation((url) => void revoked.push(url));
});

/**
 * Hosts the window with the button that opens it, as the card does.
 * @param props The props.
 * @param props.fileName The file's name.
 * @param props.load Gives the bytes.
 * @returns The button and the window.
 */
function Host({ fileName, load }: { readonly fileName: string; readonly load: () => Promise<ArrayBuffer> }) {
    const [open, setOpen] = useState(false);
    return (
        <>
            <button type="button" onClick={() => setOpen(true)}>
                Відкрити
            </button>
            <FilePreviewDialog
                open={open}
                onClose={() => setOpen(false)}
                fileName={fileName}
                isPdf={fileName.endsWith(".pdf")}
                downloadUrl="/api/v1/documents/d1/file"
                load={load}
            />
        </>
    );
}

/**
 * Opens the window with a file.
 * @param fileName The file's name.
 * @param content The content: a text in UTF-8, bytes, or what loading it fails with.
 * @returns The rendered page and the loader.
 */
async function show(fileName: string, content: string | readonly number[] | Error) {
    const given = content instanceof Error ? [] : content;
    const bytes = typeof given === "string" ? new TextEncoder().encode(given) : Uint8Array.from(given);
    const load = vi.fn(() => (content instanceof Error ? Promise.reject(content) : Promise.resolve(bytes.slice().buffer)));
    const page = renderPage(<Host fileName={fileName} load={load} />);
    await page.user.click(await screen.findByRole("button", { name: "Відкрити" }));
    return { ...page, load };
}

/**
 * The part of the window that shows the file.
 * @param fileName The file's name.
 * @returns The element.
 */
function stage(fileName: string): HTMLElement {
    return screen.getByRole("region", { name: `Вміст файлу ${fileName}` });
}

/**
 * Closes the window of a file.
 * @param user The user.
 * @param fileName The file's name.
 */
async function close(user: UserEvent, fileName: string): Promise<void> {
    const window = (await screen.findByRole("heading", { name: fileName })).closest("dialog") as HTMLElement;
    await user.click(within(window).getByRole("button", { name: "Закрити" }));
}

/**
 * Waits for the image and reports it drawn.
 * @param width Its width in pixels.
 * @returns The image.
 */
async function drawn(width = 1200): Promise<HTMLElement> {
    const image = await screen.findByRole("img", { name: "scan.png" });
    Object.defineProperty(image, "naturalWidth", { configurable: true, value: width });
    fireEvent.load(image);
    return image;
}

describe("FilePreviewDialog", () => {
    it("shows an image of the checked bytes and gives its address back when the window closes", async () => {
        const { user } = await show("scan.png", [137, 80, 78, 71]);

        const image = await drawn();
        expect(image).toHaveAttribute("src", "blob:file-1");
        expect(blobs[0]?.type).toBe("image/png");
        expect([...new Uint8Array((await blobs[0]?.arrayBuffer()) ?? new ArrayBuffer(0))]).toEqual([137, 80, 78, 71]);
        expect(revoked).toEqual([]);

        await close(user, "scan.png");
        await waitFor(() => expect(revoked).toEqual(["blob:file-1"]));
    });

    it("gives the address of an image back when the page goes away", async () => {
        const { unmount } = await show("scan.png", [137]);
        await drawn();

        unmount();

        expect(revoked).toEqual(["blob:file-1"]);
    });

    it("makes no address of an image that came after the window was closed", async () => {
        let give: (bytes: ArrayBuffer) => void = () => undefined;
        const { user } = renderPage(<Host fileName="scan.png" load={() => new Promise((resolve) => (give = resolve))} />);
        await user.click(await screen.findByRole("button", { name: "Відкрити" }));
        await close(user, "scan.png");

        give(new ArrayBuffer(4));
        await Promise.resolve();

        expect(blobs).toEqual([]);
    });

    it("zooms an image with the buttons and fits it again", async () => {
        const { user } = await show("scan.png", [137]);
        await drawn();
        const fit = screen.getByRole("button", { name: "За шириною вікна" });
        expect(fit).toBeDisabled();

        await user.click(screen.getByRole("button", { name: "Збільшити" }));
        expect(screen.getByText("125%")).toBeInTheDocument();
        await user.click(fit);
        expect(screen.getByText("100%")).toBeInTheDocument();
        // The button went off: the keyboard goes on in the image.
        expect(stage("scan.png")).toHaveFocus();
        await user.click(screen.getByRole("button", { name: "Зменшити" }));
        expect(screen.getByText("75%")).toBeInTheDocument();
    });

    it("zooms an image with the keyboard and leaves the browser's own zoom alone", async () => {
        await show("scan.png", [137]);
        await drawn();

        fireEvent.keyDown(stage("scan.png"), { key: "+" });
        fireEvent.keyDown(stage("scan.png"), { key: "+" });
        expect(screen.getByText("150%")).toBeInTheDocument();
        fireEvent.keyDown(stage("scan.png"), { key: "-" });
        expect(screen.getByText("125%")).toBeInTheDocument();
        fireEvent.keyDown(stage("scan.png"), { key: "+", ctrlKey: true });
        expect(screen.getByText("125%")).toBeInTheDocument();
        fireEvent.keyDown(stage("scan.png"), { key: "0" });
        expect(screen.getByText("100%")).toBeInTheDocument();
    });

    it("hands no image of more pixels than a page should decode to the browser", async () => {
        // Security test S10-03: a PNG of a few kilobytes that declares 30 000 × 30 000 pixels.
        const header = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
        const side = [0x00, 0x00, 0x75, 0x30];
        await show("scan.png", [...header, ...side, ...side, 8, 2, 0, 0, 0, 0, 0, 0, 0]);

        expect(await screen.findByText(/Зображення завелике, щоб показати його тут/)).toBeInTheDocument();
        expect(screen.queryByRole("img", { name: "scan.png" })).not.toBeInTheDocument();
        expect(blobs).toEqual([]);
    });

    it("says that an image is damaged", async () => {
        await show("scan.png", [1, 2, 3]);

        fireEvent.error(await screen.findByRole("img", { name: "scan.png" }));

        expect(await screen.findByText(/Не вдалося показати зображення: можливо, файл пошкоджено/)).toBeInTheDocument();
    });

    it("shows a text as text, never as markup", async () => {
        await show("data.xml", "<b>Наказ</b><script>alert(1)</script>");

        expect(await screen.findByText("<b>Наказ</b><script>alert(1)</script>")).toBeInTheDocument();
        expect(stage("data.xml").querySelector("b, script")).toBeNull();
        expect(screen.queryByText(/Показано лише початок файлу/)).not.toBeInTheDocument();
    });

    it("reads a text in Windows-1251", async () => {
        await show("note.txt", [0xcd, 0xe0, 0xea, 0xe0, 0xe7]);

        expect(await screen.findByText("Наказ")).toBeInTheDocument();
    });

    it("says that a long text is shown only in part", async () => {
        await show("note.txt", "a".repeat(maxTextBytes + 1));

        expect(await screen.findByText(/Показано лише початок файлу/)).toBeInTheDocument();
        expect(stage("note.txt").textContent).toHaveLength(maxTextBytes);
    });

    it("shows a CSV as a table and as the text it is", async () => {
        const { user } = await show("list.csv", "Посада;Кількість\nБухгалтер;2");

        const table = await screen.findByRole("table", { name: "list.csv" });
        expect(
            within(table)
                .getAllByRole("columnheader")
                .map((cell) => cell.textContent),
        ).toEqual(["Посада", "Кількість"]);
        expect(
            within(table)
                .getAllByRole("cell")
                .map((cell) => cell.textContent),
        ).toEqual(["Бухгалтер", "2"]);

        await user.click(screen.getByRole("button", { name: "Показати як текст" }));
        expect(screen.queryByRole("table")).not.toBeInTheDocument();
        expect(stage("list.csv").textContent).toBe("Посада;Кількість\nБухгалтер;2");

        await user.click(screen.getByRole("button", { name: "Показати таблицею" }));
        expect(screen.getByRole("table", { name: "list.csv" })).toBeInTheDocument();
    });

    it("shows ten rows of a CSV at a time, in the order of the file until a heading sorts them", async () => {
        const rows = Array.from({ length: 12 }, (_, index) => `Рядок ${index + 1};${12 - index}`);
        const { user } = await show("list.csv", ["Назва;Кількість", ...rows].join("\n"));

        const table = within(await screen.findByRole("table", { name: "list.csv" }));
        expect(table.getAllByRole("row")).toHaveLength(11);
        expect(table.getAllByRole("row")[1]).toHaveTextContent("Рядок 112");
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(table.getAllByRole("row")).toHaveLength(3);
        expect(table.getByText("Рядок 12")).toBeInTheDocument();

        await user.click(table.getByRole("button", { name: "Кількість" }));
        await waitFor(() => expect(table.getAllByRole("row")[1]).toHaveTextContent("Рядок 121"));
    });

    it("shows a CSV of headings alone as the text it is", async () => {
        await show("list.csv", "Назва;Кількість");

        await waitFor(() => expect(stage("list.csv").textContent).toBe("Назва;Кількість"));
        expect(screen.queryByRole("table")).not.toBeInTheDocument();
    });

    it("warns about the rows left out only while the table is shown", async () => {
        const { user } = await show("list.csv", "a,b\n".repeat(maxTableRows + 5));

        expect(await screen.findByText(/Показано лише початок файлу/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Показати як текст" }));
        expect(screen.queryByText(/Показано лише початок файлу/)).not.toBeInTheDocument();
    });

    it("shows nothing of a file with another checksum", async () => {
        await show("note.txt", new PdfError("changed"));

        expect(await screen.findByText(/Контрольна сума файлу не збігається із зареєстрованою/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Спробувати ще раз" })).not.toBeInTheDocument();
    });

    it("offers another try after a failed load", async () => {
        const { user, load } = await show("note.txt", new Error("network"));

        await user.click(await screen.findByRole("button", { name: "Спробувати ще раз" }));

        await waitFor(() => expect(load).toHaveBeenCalledTimes(2));
        expect(await screen.findByText("Не вдалося відкрити файл. Спробуйте ще раз.")).toBeInTheDocument();
    });

    it("gives a PDF to the PDF viewer", async () => {
        await show("order.pdf", "%PDF-1.7");

        expect(await screen.findByRole("region", { name: "Сторінки файлу order.pdf" })).toBeInTheDocument();
    });

    it("has no window for a file that can only be downloaded", async () => {
        const { load } = await show("drawing.svg", "<svg/>");

        expect(screen.queryByRole("heading", { name: "drawing.svg" })).not.toBeInTheDocument();
        expect(load).not.toHaveBeenCalled();
    });
});
