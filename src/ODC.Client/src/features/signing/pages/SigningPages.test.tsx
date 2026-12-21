import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeProfile } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { FakeSigningClient, makeKeyOwner, resetSigning, signing, signingCommands } from "@/test/signing";
import { SigningCancelledError, type VerifyResult } from "@/shared/signing/client";
import { SignFilesPage, VerifySignaturePage } from "./SigningPages";

vi.mock("@/shared/signing/pdfWriter", () => ({
    buildTextPdf: vi.fn((document: { lines: readonly unknown[] }) => {
        protocols.push(document);
        return Promise.resolve(new Uint8Array([0x25, 0x50, 0x44, 0x46]));
    }),
}));

/** The protocols the page asked the (mocked) PDF writer for. */
const protocols: { readonly lines: readonly unknown[] }[] = [];

vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

beforeEach(() => {
    resetSigning();
    protocols.length = 0;
});

/**
 * The hidden file input of the drop zone.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * Finds a folding panel by what its row says.
 * @param hint The line under the title (the title repeats inside, as the heading of the guide).
 * @returns The panel.
 */
function guide(hint: string): HTMLElement {
    return screen.getByText(hint).closest("details") as HTMLElement;
}

/**
 * Opens the verification page.
 * @returns The page.
 */
function renderVerify() {
    return renderPage(<VerifySignaturePage />, { path: "/signing/verify" });
}

describe("SignFilesPage", () => {
    it("reports nothing when its tab is left while the library still loads", async () => {
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        mockApi("get", "/api/v1/signing/files", { files: makePage([], { pageSize: 10 }), usedBytes: 0, quotaBytes: 1024 });
        let cancel: (reason: Error) => void = () => undefined;
        signing.loading = new Promise((_resolve, reject) => {
            cancel = reject;
        });
        const page = renderPage(<SignFilesPage />, {
            path: "/signing",
            routes: [
                { path: "/signing", element: <SignFilesPage /> },
                { path: "/signing/verify", element: <VerifySignaturePage /> },
            ],
        });
        await waitFor(() => expect(signingCommands()).toContain("init"));

        signing.loading = null;
        await page.user.click(screen.getByRole("link", { name: "Перевірити" }));
        expect(await screen.findByRole("heading", { name: "Перевірка підпису" })).toBeInTheDocument();
        expect(signingCommands()).toContain("dispose");
        cancel(new SigningCancelledError());
        await Promise.resolve();

        // The failure would have been a toast over the next tab.
        await expect(screen.findByText("Не вдалося завантажити бібліотеку підпису.", {}, { timeout: 200 })).rejects.toThrow();
        expect(screen.queryByText("Скасовано.")).not.toBeInTheDocument();
    });

    it("offers the signing of local files beside what is supported and how the key stays safe", async () => {
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        mockApi("get", "/api/v1/signing/files", { files: makePage([], { pageSize: 10 }), usedBytes: 0, quotaBytes: 1024 });
        renderPage(<SignFilesPage />, { path: "/signing" });

        expect(screen.getByRole("heading", { name: "Підписання файлів" })).toBeInTheDocument();
        const tabs = screen.getByRole("navigation", { name: "Інструменти підпису" });
        expect(within(tabs).getByRole("link", { name: "Підписати" })).toHaveAttribute("aria-current", "page");
        expect(within(tabs).getByRole("link", { name: "Перевірити" })).toHaveAttribute("href", "/signing/verify");
        // The guides are read once, the tool every day: folded, under names of their own.
        expect(guide("Ключі, формати, рівні й алгоритми підпису")).not.toHaveAttribute("open");
        expect(guide("Що бачить браузер, а що сервер")).not.toHaveAttribute("open");
        const support = within(screen.getByRole("region", { name: "Що підтримується" }));
        for (const chapter of ["Ключ", "Формат", "Рівень", "Алгоритм і надавач"]) {
            expect(support.getByRole("heading", { name: chapter, level: 3 })).toBeInTheDocument();
        }
        for (const format of ["ASiC-E", "PAdES", "CAdES", "XAdES", "ASiC-S"]) {
            expect(support.getByRole("heading", { name: format, level: 4 })).toBeInTheDocument();
        }
        // A file key makes an advanced signature: the page never calls it a qualified one.
        expect(support.getByText(/За законом підпис файловим ключем — удосконалений/)).toBeInTheDocument();

        const security = within(screen.getByRole("region", { name: "Безпека" }));
        expect(security.getByText(/ніколи не надсилаються на сервер/)).toBeInTheDocument();
        const key = security.getByRole("row", { name: /Особистий ключ/ });
        expect(
            within(key)
                .getAllByRole("cell")
                .map((cell) => cell.textContent),
        ).toEqual(["Лише під час підпису", "Ніколи", "Ніколи"]);
        await waitFor(() => expect(signingCommands()).toContain("init"));
        // Nothing is kept yet, so nothing is said about it.
        expect(screen.queryByRole("heading", { name: "Мої підписані файли" })).not.toBeInTheDocument();
    });
});

describe("SignFilesPage without a taxpayer number", () => {
    it("lists no kept files: without the number nothing is kept", async () => {
        mockApi("get", "/api/v1/profile", makeProfile());
        renderPage(<SignFilesPage />, { path: "/signing" });

        expect(await screen.findByText("Не вказано")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Мої підписані файли" })).not.toBeInTheDocument();
        await waitFor(() => expect(signingCommands()).toContain("init"));
    });
});

describe("VerifySignaturePage", () => {
    it("shows who signed, when and by which time source, warns about a later change and saves the signed content", async () => {
        const saved = captureDownloads();
        signing.verifyResult = {
            format: "PAdES",
            container: "PDF",
            changedAfterSigning: true,
            content: { name: "nakaz.pdf", data: new Uint8Array([1, 2, 3]) },
            signatures: [
                { signer: makeKeyOwner(), time: "2026-11-30T08:00:00Z", isTimeStamp: true, isClaimed: false },
                {
                    signer: { ...makeKeyOwner(), fullName: "", commonName: "Ковальчук І." },
                    time: "2026-11-30T09:00:00Z",
                    isTimeStamp: false,
                    isClaimed: true,
                },
                { signer: makeKeyOwner(), time: "2026-11-30T10:00:00Z", isTimeStamp: false, isClaimed: false },
            ],
        };
        const page = renderVerify();
        expect(screen.getByRole("link", { name: "Перевірити" })).toHaveAttribute("aria-current", "page");
        // Choosing the files is enough: there is no button to press first.
        expect(screen.queryByRole("button", { name: /Перевірити/ })).not.toBeInTheDocument();
        expect(screen.getByRole("region", { name: "Безпека" })).toBeInTheDocument();
        expect(screen.queryByRole("region", { name: "Що підтримується" })).not.toBeInTheDocument();

        await page.user.upload(fileInput(), [new File(["sig"], "nakaz.pdf.p7s"), new File(["pdf"], "nakaz.pdf")]);
        expect(screen.getByText("nakaz.pdf.p7s, nakaz.pdf")).toBeInTheDocument();

        // The signatures hold for an earlier version: the file as it is now is never called valid.
        expect(await screen.findByText("Файл змінено після останнього підпису")).toBeInTheDocument();
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
        expect(screen.getByText("PAdES · PDF · підписів: 3")).toBeInTheDocument();
        // Every signer as Дія lists them: numbered, the time with what confirms it, the container and the level.
        expect(screen.getByText("Підписувач - 1")).toBeInTheDocument();
        expect(screen.getByText("Підписувач - 2")).toBeInTheDocument();
        // The short line names the signer, the card names them in its head and in Дія's first row.
        expect(screen.getAllByText("Ковальчук І.")).toHaveLength(3);
        expect(screen.getByText("Час підпису (підтверджено кваліфікованою позначкою часу для даних від Надавача)")).toBeInTheDocument();
        expect(screen.getByText("Час підпису (вказаний у документі, не підтверджено кваліфікованою позначкою часу)")).toBeInTheDocument();
        // Only the cards in reach are drawn: the third one with the second.
        await page.user.click(screen.getByRole("button", { name: "Наступний підпис" }));
        expect(
            screen.getByText("Час підпису (не підтверджено кваліфікованою позначкою часу для підпису від Надавача)"),
        ).toBeInTheDocument();
        expect(screen.getAllByText("Підписаний PDF-файл (PAdES)")).toHaveLength(3);
        expect(screen.getAllByText("1234567890")).toHaveLength(3);
        expect(signing.calls).toContainEqual({ command: "verify", files: ["nakaz.pdf.p7s", "nakaz.pdf"] });

        // The protocol of the verification, named as Дія names it, made in the browser.
        await page.user.click(screen.getByRole("button", { name: "Завантажити протокол nakaz_Validation_Report.pdf" }));
        await waitFor(() => expect(saved.map((file) => file.name)).toEqual(["nakaz_Validation_Report.pdf"]));
        expect(JSON.stringify(protocols[0]?.lines)).toContain("ПРОТОКОЛ");
        expect(JSON.stringify(protocols[0]?.lines)).toContain("Назва файлу без підпису");
        expect(JSON.stringify(protocols[0]?.lines)).toContain("nakaz.pdf.p7s");
        saved.length = 0;

        await page.user.click(screen.getByRole("button", { name: "Завантажити nakaz.pdf" }));
        expect(saved.map((file) => file.name)).toEqual(["nakaz.pdf"]);

        // Choosing another file verifies it instead.
        signing.verifyResult = {
            ...signing.verifyResult,
            container: "other.pdf",
            changedAfterSigning: false,
            signatures: signing.verifyResult.signatures.slice(0, 1),
        };
        await page.user.upload(fileInput(), new File(["x"], "other.pdf"));
        expect(await screen.findByText("Підписи дійсні")).toBeInTheDocument();
        expect(screen.getByText("PAdES · other.pdf · підписів: 1")).toBeInTheDocument();
        expect(screen.queryByText("Файл змінено після останнього підпису")).not.toBeInTheDocument();
        expect(signing.calls.at(-1)).toEqual({ command: "verify", files: ["other.pdf"] });
    });

    it("shows the answer about the files chosen last, whichever verification ends first", async () => {
        /** Answers a verification with one valid signature. */
        const answer = (container: string): VerifyResult => ({
            format: "PAdES",
            container,
            content: null,
            signatures: [{ signer: makeKeyOwner(), time: "2026-11-30T08:00:00Z", isTimeStamp: false, isClaimed: true }],
        });
        let finishFirst: (result: VerifyResult) => void = () => undefined;
        const verify = vi
            .spyOn(FakeSigningClient.prototype, "verify")
            .mockImplementationOnce(() => new Promise((resolve) => (finishFirst = resolve)))
            .mockImplementationOnce(() => Promise.resolve(answer("second.pdf")));
        const page = renderVerify();

        await page.user.upload(fileInput(), new File(["1"], "first.pdf"));
        await waitFor(() => expect(verify).toHaveBeenCalledTimes(1));
        await page.user.upload(fileInput(), new File(["2"], "second.pdf"));
        expect(await screen.findByText("PAdES · second.pdf · підписів: 1")).toBeInTheDocument();

        finishFirst(answer("first.pdf"));
        await new Promise((resolve) => setTimeout(resolve, 50));
        expect(screen.getByText("PAdES · second.pdf · підписів: 1")).toBeInTheDocument();
        expect(screen.queryByText("PAdES · first.pdf · підписів: 1")).not.toBeInTheDocument();
        verify.mockRestore();
    });

    it("takes the signed file of a signature kept apart and verifies both", async () => {
        signing.verifyFailure = new Error("Оберіть також підписаний файл.");
        const page = renderVerify();
        await page.user.upload(fileInput(), new File(["sig"], "nakaz.docx.p7s"));
        expect(await screen.findByText("Оберіть також підписаний файл.")).toBeInTheDocument();

        signing.verifyResult = {
            format: "CAdES",
            container: "nakaz.docx.p7s",
            content: null,
            signatures: [{ signer: makeKeyOwner(), time: "2026-11-30T08:00:00Z", isTimeStamp: true, isClaimed: false }],
        };
        const add = screen.getByText("Додати підписаний файл").closest("label")?.querySelector("input") as HTMLInputElement;
        fireEvent.change(add, { target: { files: [new File(["doc"], "nakaz.docx")] } });

        expect(await screen.findByText("Підписи дійсні")).toBeInTheDocument();
        expect(signing.calls.at(-1)).toEqual({ command: "verify", files: ["nakaz.docx.p7s", "nakaz.docx"] });
        expect(screen.queryByText("Додати підписаний файл")).not.toBeInTheDocument();
    });

    it("warns instead of calling the signatures valid when the PDF's structure could not be checked (R6-Q01)", async () => {
        signing.verifyResult = {
            format: "PAdES",
            container: "nakaz.pdf",
            structureUnchecked: true,
            content: null,
            signatures: [{ signer: makeKeyOwner(), time: "2026-11-30T08:00:00Z", isTimeStamp: false, isClaimed: true }],
        };
        const page = renderVerify();
        await page.user.upload(fileInput(), new File(["pdf"], "nakaz.pdf"));

        const warning = (await screen.findByText("Будову PDF не вдалося перевірити")).closest("[role]");
        expect(warning).toHaveAttribute("role", "alert");
        expect(within(warning as HTMLElement).getByText("PAdES · nakaz.pdf · підписів: 1")).toBeInTheDocument();
        expect(within(warning as HTMLElement).getByText(/браузер не зміг прочитати будову файлу/)).toBeInTheDocument();
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
        expect(screen.queryByText("Файл змінено після останнього підпису")).not.toBeInTheDocument();
        // The signatures the library read are still listed.
        expect(screen.getByText("Підписувач")).toBeInTheDocument();
        // One signature is one card: its head and Дія's rows («Підписувач», «П.І.Б.»).
        expect(screen.getAllByText("Шевченко Тарас Григорович")).toHaveLength(3);
    });

    it("reports a file that does not pass and a library that cannot load", async () => {
        signing.verifyFailure = new Error("У файлі не знайдено підписів.");
        const page = renderVerify();
        await page.user.upload(fileInput(), new File(["x"], "plain.pdf"));

        expect(await screen.findByText("У файлі не знайдено підписів.")).toBeInTheDocument();
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
        // A PDF holds its signatures inside: no other file would help.
        expect(screen.queryByText("Додати підписаний файл")).not.toBeInTheDocument();
        await page.user.click(await screen.findByRole("button", { name: "Перевірити ще раз" }));
        await waitFor(() => expect(signingCommands().filter((command) => command === "verify")).toHaveLength(2));
        await waitFor(() => expect(screen.getByRole("button", { name: "Перевірити ще раз" })).toBeEnabled());
        page.unmount();
        expect(signingCommands()).toContain("dispose");

        resetSigning();
        signing.initFailure = new Error("Не вдалося завантажити бібліотеку підпису.");
        renderVerify();
        expect(await screen.findByText("Перевірку не пройдено")).toBeInTheDocument();
        expect(screen.getByText("Не вдалося завантажити бібліотеку підпису.")).toBeInTheDocument();
    });
});
