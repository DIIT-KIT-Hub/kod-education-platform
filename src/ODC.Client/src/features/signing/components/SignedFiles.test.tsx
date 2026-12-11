import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/shared/api/schema";
import { captureDownloads } from "@/test/downloads";
import { makePage } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem } from "@/test/server";
import { SignedFiles } from "./SignedFiles";

/**
 * A signed file kept in the cabinet.
 * @param overrides The fields to change.
 * @returns The file.
 */
function makeSignedFile(overrides: Partial<Schemas["SignedFileDto"]> = {}): Schemas["SignedFileDto"] {
    return {
        id: "f-1",
        title: "Наказ.pdf",
        fileCount: 1,
        format: "CAdES",
        packaging: "Detached",
        level: "BES",
        signatureFileName: "Наказ.pdf.p7s",
        totalSize: 2048,
        createdAt: "2026-12-01T10:00:00Z",
        signedAt: "2026-12-01T09:59:00Z",
        check: "Server",
        unverified: null,
        signerName: "Іваненко Іван",
        issuerName: "КНЕДП",
        originals: [{ id: "o-1", fileName: "Наказ.pdf", size: 1024 }],
        ...overrides,
    };
}

/**
 * The answer of the list of signed files.
 * @param items The files of the page.
 * @param overrides The space and the total.
 * @returns The answer.
 */
function makeSignedFiles(
    items: Schemas["SignedFileDto"][],
    overrides: { usedBytes?: number; quotaBytes?: number; totalCount?: number; page?: number } = {},
): Schemas["SignedFilesDto"] {
    return {
        files: makePage(items, { page: overrides.page ?? 1, pageSize: 12, totalCount: overrides.totalCount ?? items.length }),
        usedBytes: overrides.usedBytes ?? 2048,
        quotaBytes: overrides.quotaBytes ?? 1024 * 1024,
    };
}

/**
 * Waits for a toast with a text.
 * @param text The text.
 * @returns The toast.
 */
async function findToast(text: string): Promise<HTMLElement> {
    return await waitFor(() => {
        const match = [...document.querySelectorAll<HTMLElement>("[data-tone]")].find((item) => item.textContent === text);
        expect(match, `toast "${text}"`).toBeDefined();
        return match as HTMLElement;
    });
}

/**
 * Renders the card of signed files.
 * @returns The rendered page.
 */
function renderFiles() {
    return renderPage(<SignedFiles />);
}

describe("SignedFiles", () => {
    it("lists the kept files with the space they take, how the server checked them and their downloads", async () => {
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile()], { usedBytes: 950, quotaBytes: 1000 }));
        renderFiles();

        expect(await screen.findByText("Наказ.pdf", { selector: "p" })).toBeInTheDocument();
        const meter = screen.getByRole("meter", { name: "Місце для підписаних файлів" });
        expect(meter).toHaveAttribute("aria-valuenow", "95");
        expect(meter).toHaveAttribute("data-full", "true");
        expect(screen.getByText("Перевірено сервером: Іваненко Іван")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Підпис" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Наказ.pdf" })).toBeInTheDocument();
        expect(screen.getByPlaceholderText("Назва підписаного файлу")).toBeInTheDocument();
    });

    it("says why the server did not verify a file, by its code or as it is", async () => {
        mockApi(
            "get",
            "/api/v1/signing/files",
            makeSignedFiles([
                makeSignedFile({ id: "f-1", title: "Перший.xml", check: null, unverified: "certificate_untrusted", signerName: null }),
                makeSignedFile({ id: "f-2", title: "Другий.xml", check: null, unverified: "something_new", signerName: null }),
                makeSignedFile({ id: "f-3", title: "Третій.xml", check: "Server", signerName: null, originals: [] }),
            ]),
        );
        renderFiles();

        expect(await screen.findByText("Не перевірено сервером: сертифікат не з довіреного переліку")).toBeInTheDocument();
        expect(screen.getByText("Не перевірено сервером: something_new")).toBeInTheDocument();
        expect(screen.getByText("Перевірено сервером")).toBeInTheDocument();
    });

    it("shows an empty card without the search when nothing is kept", async () => {
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([], { usedBytes: 0, quotaBytes: 0 }));
        renderFiles();

        expect(await screen.findByText("Підписаних файлів ще немає")).toBeInTheDocument();
        expect(screen.getByRole("meter", { name: "Місце для підписаних файлів" })).toHaveAttribute("aria-valuenow", "0");
        expect(screen.queryByPlaceholderText("Назва підписаного файлу")).not.toBeInTheDocument();
    });

    it("searches by name from the first page and says when nothing is found", async () => {
        const calls = mockApi("get", "/api/v1/signing/files", ({ query }) =>
            json(query.get("Search") ? makeSignedFiles([]) : makeSignedFiles([makeSignedFile()], { totalCount: 30 })),
        );
        const { user } = renderFiles();

        await screen.findByText("Наказ.pdf", { selector: "p" });
        expect(screen.getByRole("navigation", { name: /сторін/i })).toBeInTheDocument();
        await user.type(screen.getByPlaceholderText("Назва підписаного файлу"), "Звіт{Enter}");

        expect(await screen.findByText("Нічого не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Спробуйте іншу назву.")).toBeInTheDocument();
        const last = calls.at(-1);
        expect(last?.query.get("Search")).toBe("Звіт");
        expect(last?.query.get("Page")).toBe("1");

        await user.clear(screen.getByPlaceholderText("Назва підписаного файлу"));
        await user.keyboard("{Enter}");
        // An empty search shows every file again (the first page, read before the search).
        expect(await screen.findByText("Наказ.pdf", { selector: "p" })).toBeInTheDocument();
        expect(calls.every((call) => call.query.get("Page") === "1")).toBe(true);
    });

    it("downloads the signature and a kept file, and reports a failed download", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile()]));
        mockApi("get", "/api/v1/signing/files/{id}/signature", () => file("Nakaz.pdf.p7s"));
        mockApi("get", "/api/v1/signing/files/{id}/originals/{originalId}", problem(404, "not_found", "Файл не знайдено."));
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: "Підпис" }));
        await waitFor(() => expect(saved.map(({ name }) => name)).toEqual(["Nakaz.pdf.p7s"]));

        await user.click(screen.getByRole("button", { name: "Наказ.pdf" }));
        await findToast("Файл не знайдено.");
    });

    it("deletes a file after the question and refreshes the list", async () => {
        let deleted = false;
        mockApi("get", "/api/v1/signing/files", () => json(makeSignedFiles(deleted ? [] : [makeSignedFile()])));
        const removals = mockApi("delete", "/api/v1/signing/files/{id}", () => {
            deleted = true;
            return new Response(null, { status: 204 });
        });
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: "Видалити" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити підписаний файл?" })).closest("dialog") as HTMLElement;
        const confirmButtons = within(dialog).getAllByRole("button", { name: "Видалити" });
        await user.click(confirmButtons.at(-1) as HTMLElement);

        await findToast("Файл видалено.");
        expect(removals[0]?.path).toBe("/api/v1/signing/files/f-1");
        expect(removals[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
        expect(await screen.findByText("Підписаних файлів ще немає")).toBeInTheDocument();
    });

    it("keeps the file when the question is cancelled and reports a refused deletion", async () => {
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile()]));
        const removals = mockApi("delete", "/api/v1/signing/files/{id}", problem(409, "conflict", "Файл уже видаляється."));
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: "Видалити" }));
        let dialog = (await screen.findByRole("heading", { name: "Видалити підписаний файл?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getByRole("button", { name: "Скасувати" }));
        expect(removals).toHaveLength(0);

        await user.click(screen.getByRole("button", { name: "Видалити" }));
        dialog = (await screen.findByRole("heading", { name: "Видалити підписаний файл?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getAllByRole("button", { name: "Видалити" }).at(-1) as HTMLElement);

        await findToast("Файл уже видаляється.");
        expect(removals).toHaveLength(1);
    });
});
