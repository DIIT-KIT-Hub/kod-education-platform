import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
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
    overrides: { usedBytes?: number; quotaBytes?: number; totalCount?: number; page?: number; pageSize?: number } = {},
): Schemas["SignedFilesDto"] {
    return {
        files: makePage(items, {
            page: overrides.page ?? 1,
            pageSize: overrides.pageSize ?? 10,
            totalCount: overrides.totalCount ?? items.length,
        }),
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
 * Renders the section of signed files.
 * @returns The rendered page.
 */
function renderFiles() {
    return renderPage(<SignedFiles />);
}

describe("SignedFiles", () => {
    it("lists the kept files with the space they take, how the server checked them and their downloads", async () => {
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile()], { usedBytes: 950, quotaBytes: 1000 }));
        renderFiles();

        expect(await screen.findByText("Наказ.pdf")).toBeInTheDocument();
        const meter = screen.getByRole("meter", { name: "Місце для підписаних файлів" });
        expect(meter).toHaveAttribute("aria-valuenow", "95");
        expect(meter).toHaveAttribute("data-full", "true");
        const row = within(within(screen.getByRole("table", { name: "Мої підписані файли" })).getAllByRole("row")[1] as HTMLElement);
        expect(row.getByText("Наказ.pdf.p7s")).toBeInTheDocument();
        expect(row.getByText("CAdES-BES")).toBeInTheDocument();
        expect(row.getByText("Перевірено")).toBeInTheDocument();
        expect(row.getByText("Іваненко Іван")).toBeInTheDocument();
        expect(row.getByRole("button", { name: "Підпис" })).toBeInTheDocument();
        expect(row.getByRole("button", { name: "Завантажити Наказ.pdf" })).toBeInTheDocument();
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

        expect(await screen.findByText("видавця сертифіката немає в Довірчому списку")).toBeInTheDocument();
        expect(screen.getByText("something_new")).toBeInTheDocument();
        expect(screen.getAllByText("Не перевірено")).toHaveLength(2);
        expect(screen.getByText("Перевірено")).toBeInTheDocument();
    });

    it("shows ten files at first, sorts them, and turns pages and their size", async () => {
        const calls = mockApi("get", "/api/v1/signing/files", ({ query }) =>
            json(
                makeSignedFiles([makeSignedFile()], {
                    totalCount: 45,
                    page: Number(query.get("Page")),
                    pageSize: Number(query.get("PageSize")),
                }),
            ),
        );
        const { user } = renderFiles();

        expect(await screen.findByText("1–10 з 45")).toBeInTheDocument();
        expect(calls[0]?.query.get("PageSize")).toBe("10");
        expect(calls[0]?.query.has("SortBy")).toBe(false);

        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        expect(await screen.findByText("11–20 з 45")).toBeInTheDocument();

        // Another order starts from the first page.
        await user.click(screen.getByRole("button", { name: "Розмір" }));
        expect(await screen.findByText("1–10 з 45")).toBeInTheDocument();
        expect(calls.at(-1)?.query.get("SortBy")).toBe("size");
        expect(calls.at(-1)?.query.get("Descending")).toBe("false");
        expect(screen.getByRole("columnheader", { name: "Розмір" })).toHaveAttribute("aria-sort", "ascending");

        await chooseOption(user, "На сторінці", "20");
        expect(await screen.findByText("1–20 з 45")).toBeInTheDocument();
    });

    it.each([
        ["Файл", "title"],
        ["Формат", "format"],
        ["Перевірка", "check"],
        ["Збережено", "created"],
    ])("lets the server sort by «%s»", async (heading, key) => {
        const calls = mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile()]));
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: heading }));
        await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
    });

    it("pages the files of a signature over more than ten", async () => {
        const originals = Array.from({ length: 12 }, (_, index) => ({ id: `o-${index + 1}`, fileName: `file-${index + 1}.txt`, size: 10 }));
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile({ title: "Файли", fileCount: 12, originals })]));
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: "Показати підписані файли (12)" }));
        const dialog = within((await screen.findByRole("heading", { name: "Підписані файли" })).closest("dialog") as HTMLElement);
        expect(dialog.getAllByRole("listitem")).toHaveLength(10);
        await user.click(dialog.getByRole("button", { name: "Наступна сторінка" }));
        expect(dialog.getAllByRole("listitem")).toHaveLength(2);
        expect(dialog.getByText("file-12.txt")).toBeInTheDocument();
    });

    it("lists the files of a signature over several of them in a dialog", async () => {
        const originals = [
            { id: "o-1", fileName: "a.txt", size: 10 },
            { id: "o-2", fileName: "b.txt", size: 20 },
        ];
        mockApi("get", "/api/v1/signing/files", makeSignedFiles([makeSignedFile({ title: "a.txt, b.txt", fileCount: 2, originals })]));
        const asked = mockApi("get", "/api/v1/signing/files/{id}/originals/{originalId}", () => file("b.txt"));
        const saved = captureDownloads();
        const { user } = renderFiles();

        await user.click(await screen.findByRole("button", { name: "Показати підписані файли (2)" }));
        const dialog = within((await screen.findByRole("heading", { name: "Підписані файли" })).closest("dialog") as HTMLElement);
        expect(dialog.getByText("a.txt")).toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Завантажити b.txt" }));
        await waitFor(() => expect(saved.map(({ name }) => name)).toEqual(["b.txt"]));
        expect(asked[0]?.path).toBe("/api/v1/signing/files/f-1/originals/o-2");
    });

    it("shows nothing at all while nothing is kept, and the section once something is", async () => {
        let kept: Schemas["SignedFileDto"][] = [];
        const calls = mockApi("get", "/api/v1/signing/files", () => json(makeSignedFiles(kept, { usedBytes: 0 })));
        const { queryClient } = renderFiles();

        await waitFor(() => expect(calls).toHaveLength(1));
        await waitFor(() => expect(queryClient.isFetching()).toBe(0));
        expect(screen.queryByRole("heading", { name: "Мої підписані файли" })).not.toBeInTheDocument();
        expect(screen.queryByRole("meter")).not.toBeInTheDocument();
        expect(screen.queryByPlaceholderText("Назва підписаного файлу")).not.toBeInTheDocument();

        // The signing wizard kept a copy and asks for the list again.
        kept = [makeSignedFile()];
        await queryClient.invalidateQueries();
        expect(await screen.findByRole("heading", { name: "Мої підписані файли" })).toBeInTheDocument();
        expect(screen.getByText("Наказ.pdf")).toBeInTheDocument();
    });

    it("searches by name from the first page and says when nothing is found", async () => {
        const calls = mockApi("get", "/api/v1/signing/files", ({ query }) =>
            json(query.get("Search") ? makeSignedFiles([]) : makeSignedFiles([makeSignedFile()], { totalCount: 30 })),
        );
        const { user } = renderFiles();

        await screen.findByText("Наказ.pdf");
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
        expect(await screen.findByText("Наказ.pdf")).toBeInTheDocument();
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

        await user.click(screen.getByRole("button", { name: "Завантажити Наказ.pdf" }));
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

        await findToast("Файл видалено");
        expect(removals[0]?.path).toBe("/api/v1/signing/files/f-1");
        expect(removals[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
        // The last file is gone, and the section with it.
        await waitFor(() => expect(screen.queryByRole("heading", { name: "Мої підписані файли" })).not.toBeInTheDocument());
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
