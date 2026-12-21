import { fireEvent, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { makeAuthContext } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { PhotoForm } from "./PhotoForm";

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

beforeEach(() => {
    vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:photo");
    vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
});

afterEach(() => {
    vi.restoreAllMocks();
});

/**
 * Renders the form.
 * @returns The page and the callback told after a save.
 */
function renderForm() {
    const onSaved = vi.fn(() => Promise.resolve());
    return { page: renderPage(<PhotoForm onSaved={onSaved} />), onSaved };
}

/**
 * The hidden file input of the picker.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

describe("PhotoForm", () => {
    it("uploads the chosen photo with its square, reloads the session and moves on", async () => {
        const uploaded = mockApi("put", "/api/v1/profile/photo", { id: "photo-1" });
        const reloaded = mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const { page, onSaved } = renderForm();
        const save = screen.getByRole("button", { name: "Зберегти фото" });

        await page.user.upload(fileInput(), new File(["png"], "me.png", { type: "image/png" }));
        const frame = await screen.findByRole("img", { name: "Попередній перегляд фото" });
        Object.defineProperty(frame, "clientWidth", { value: 200 });
        const image = frame.querySelector("img") as HTMLImageElement;
        Object.defineProperty(image, "naturalWidth", { value: 200 });
        Object.defineProperty(image, "naturalHeight", { value: 400 });
        fireEvent.load(image);
        await page.user.click(save);

        expect(await screen.findByText("Фото збережено")).toBeInTheDocument();
        await waitFor(() => expect(onSaved).toHaveBeenCalledOnce());
        expect(reloaded).toHaveLength(1);
        const form = uploaded[0]?.body as FormData;
        expect((form.get("file") as File).name).toBe("me.png");
        expect(form.get("cropLeft")).toBe("0");
        expect(form.get("cropTop")).toBe("0.25");
        expect(form.get("cropWidth")).toBe("1");
        expect(form.get("cropHeight")).toBe("0.5");
        expect(uploaded[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("sends a photo whose preview has not loaded without a square and says why the server refused it", async () => {
        const uploaded = mockApi("put", "/api/v1/profile/photo", problem(400, "image_too_complex", "Фото надто складне."));
        const { page, onSaved } = renderForm();

        await page.user.upload(fileInput(), new File(["png"], "me.png", { type: "image/png" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти фото" }));

        expect(await screen.findByText("Фото надто складне.")).toBeInTheDocument();
        expect((uploaded[0]?.body as FormData).get("cropLeft")).toBeNull();
        expect(onSaved).not.toHaveBeenCalled();
        expect(screen.getByRole("button", { name: "Зберегти фото" })).toBeEnabled();
    });

    it("asks for a photo when the button is pressed without one", async () => {
        const uploaded = mockApi("put", "/api/v1/profile/photo", { id: "photo-1" });
        const { page, onSaved } = renderForm();

        await page.user.click(screen.getByRole("button", { name: "Зберегти фото" }));

        expect(await screen.findByText("Оберіть фото.")).toBeInTheDocument();
        expect(uploaded).toHaveLength(0);
        expect(onSaved).not.toHaveBeenCalled();
    });
});
