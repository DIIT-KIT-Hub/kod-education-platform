import { fireEvent, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { PhotoPicker, type PhotoSelection } from "./PhotoPicker";

// The browser's image decoding is not part of these tests: a photo is "shrunk" to itself.
vi.mock("@/shared/lib/image", () => ({
    imageAccept: "image/jpeg,image/png,image/webp,image/avif,image/gif",
    /**
     * Stands in for the shrinking of large photos.
     * @param file The photo.
     * @returns The same photo.
     */
    shrinkImage: (file: File) => Promise.resolve(file),
}));

/** What the picker reported, oldest first. */
let selections: (PhotoSelection | null)[] = [];

beforeEach(() => {
    selections = [];
    vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:photo");
    vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
    HTMLElement.prototype.setPointerCapture = vi.fn();
});

afterEach(() => {
    vi.restoreAllMocks();
});

/**
 * Renders the picker.
 * @param disabled Whether it is blocked.
 * @returns The page.
 */
function renderPicker(disabled = false) {
    return renderPage(<PhotoPicker disabled={disabled} onChange={(selection) => selections.push(selection)} />);
}

/**
 * The hidden file input of the drop zone.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * The square last reported.
 * @returns The crop rounded to three digits.
 */
function lastCrop(): Record<string, number> | null {
    const crop = selections.at(-1)?.crop;
    return crop ? Object.fromEntries(Object.entries(crop).map(([key, value]) => [key, Math.round(value * 1000) / 1000 + 0])) : null;
}

/**
 * Chooses a photo and lets its preview load as a 400 × 200 image in a 200 px frame.
 * @param page The rendered page.
 */
async function chooseLoaded(page: ReturnType<typeof renderPicker>): Promise<void> {
    await page.user.upload(fileInput(), new File(["png"], "me.png", { type: "image/png" }));
    const frame = await screen.findByRole("img", { name: "Попередній перегляд фото" });
    Object.defineProperty(frame, "clientWidth", { value: 200 });
    frame.getBoundingClientRect = () => DOMRect.fromRect({ x: 0, y: 0, width: 200, height: 200 });
    const image = frame.querySelector("img") as HTMLImageElement;
    Object.defineProperty(image, "naturalWidth", { value: 400 });
    Object.defineProperty(image, "naturalHeight", { value: 200 });
    fireEvent.load(image);
}

describe("PhotoPicker", () => {
    it("reports the photo at once and its centred square once the preview loads", async () => {
        const page = renderPicker();

        await chooseLoaded(page);

        expect(selections[0]).toEqual({ file: expect.objectContaining({ name: "me.png" }) as File, crop: null });
        expect(lastCrop()).toEqual({ left: 0.25, top: 0, width: 0.5, height: 1 });
        expect(screen.getByText("me.png")).toBeInTheDocument();
        expect(screen.getByText("Натисніть або перетягніть інше фото, щоб замінити.")).toBeInTheDocument();
    });

    it("moves the square with the arrows and the pointer and never past the edge of the photo", async () => {
        const page = renderPicker();
        await chooseLoaded(page);
        const frame = screen.getByRole("img", { name: "Попередній перегляд фото" });

        fireEvent.keyDown(frame, { key: "ArrowRight" });
        expect(lastCrop()).toEqual({ left: 0.27, top: 0, width: 0.5, height: 1 });
        fireEvent.keyDown(frame, { key: "ArrowLeft" });
        fireEvent.keyDown(frame, { key: "ArrowUp" });
        fireEvent.keyDown(frame, { key: "ArrowDown" });
        expect(lastCrop()).toEqual({ left: 0.25, top: 0, width: 0.5, height: 1 });

        // Dragged 300 px to the right: the photo stops at its left edge.
        fireEvent.pointerDown(frame, { pointerId: 1, clientX: 0, clientY: 0 });
        fireEvent.pointerMove(frame, { pointerId: 1, clientX: 300, clientY: 0 });
        expect(lastCrop()).toEqual({ left: 0, top: 0, width: 0.5, height: 1 });
        fireEvent.pointerUp(frame, { pointerId: 1 });
        const count = selections.length;
        fireEvent.pointerMove(frame, { pointerId: 1, clientX: 0, clientY: 0 });
        expect(selections).toHaveLength(count);
    });

    it("brings a pressed place to the middle for whoever cannot drag", async () => {
        const page = renderPicker();
        await chooseLoaded(page);
        const frame = screen.getByRole("img", { name: "Попередній перегляд фото" });

        // The photo is 400 px wide in a frame of 200, shown from 100: a press 50 px right of the middle moves it by 50.
        fireEvent.pointerDown(frame, { pointerId: 1, clientX: 150, clientY: 100 });
        fireEvent.pointerUp(frame, { pointerId: 1, clientX: 150, clientY: 100 });
        expect(lastCrop()).toEqual({ left: 0.375, top: 0, width: 0.5, height: 1 });

        // A hand that trembles by a pixel still presses, and the photo never leaves the frame.
        fireEvent.pointerDown(frame, { pointerId: 2, clientX: 199, clientY: 100 });
        fireEvent.pointerMove(frame, { pointerId: 2, clientX: 200, clientY: 101 });
        fireEvent.pointerUp(frame, { pointerId: 2, clientX: 200, clientY: 101 });
        expect(lastCrop()).toEqual({ left: 0.5, top: 0, width: 0.5, height: 1 });

        // A drag ends where it was let go, and a press that was called off moves nothing.
        fireEvent.pointerDown(frame, { pointerId: 3, clientX: 100, clientY: 100 });
        fireEvent.pointerMove(frame, { pointerId: 3, clientX: 140, clientY: 100 });
        fireEvent.pointerUp(frame, { pointerId: 3, clientX: 140, clientY: 100 });
        expect(lastCrop()).toEqual({ left: 0.4, top: 0, width: 0.5, height: 1 });
        fireEvent.pointerDown(frame, { pointerId: 4, clientX: 10, clientY: 100 });
        fireEvent.pointerCancel(frame, { pointerId: 4, clientX: 10, clientY: 100 });
        expect(lastCrop()).toEqual({ left: 0.4, top: 0, width: 0.5, height: 1 });
    });

    it("zooms with the slider, the keys and the wheel between one and four times", async () => {
        const page = renderPicker();
        await chooseLoaded(page);
        const frame = screen.getByRole("img", { name: "Попередній перегляд фото" });
        const slider = screen.getByRole("slider", { name: "Масштаб" });

        fireEvent.change(slider, { target: { value: "2" } });
        expect(lastCrop()).toMatchObject({ width: 0.25, height: 0.5 });
        fireEvent.keyDown(frame, { key: "-" });
        expect(slider).toHaveValue("1.9");
        fireEvent.keyDown(frame, { key: "+" });
        fireEvent.keyDown(frame, { key: "+" });
        expect(slider).toHaveValue("2.1");

        fireEvent.wheel(frame, { deltaY: -100, clientX: 100, clientY: 100 });
        expect(Number((slider as HTMLInputElement).value)).toBeCloseTo(2.31);
        fireEvent.change(slider, { target: { value: "9" } });
        expect(slider).toHaveValue("4");
        fireEvent.wheel(frame, { deltaY: 100, clientX: 100, clientY: 100 });
        expect(Number((slider as HTMLInputElement).value)).toBeCloseTo(3.64, 1);
        fireEvent.change(slider, { target: { value: "0.5" } });
        expect(slider).toHaveValue("1");
        expect(lastCrop()).toMatchObject({ width: 0.5, height: 1 });
    });

    it("forgets a file that is no photo or cannot be shown and stays blocked while disabled", async () => {
        const page = renderPicker();

        await page.user.upload(fileInput(), new File(["heic"], "photo.png", { type: "image/png" }));
        const frame = await screen.findByRole("img", { name: "Попередній перегляд фото" });
        fireEvent.error(frame.querySelector("img") as HTMLImageElement);
        expect(screen.queryByRole("img", { name: "Попередній перегляд фото" })).not.toBeInTheDocument();
        expect(selections.at(-1)?.crop).toBeNull();

        const transfer = new DataTransfer();
        transfer.items.add(new File(["text"], "notes.txt", { type: "text/plain" }));
        fireEvent.change(fileInput(), { target: { files: transfer.files } });
        await waitFor(() => expect(selections.at(-1)).toBeNull());
        expect(screen.getByText("Оберіть або перетягніть фото")).toBeInTheDocument();

        page.unmount();
        renderPicker(true);
        expect(fileInput()).toBeDisabled();
    });
});
