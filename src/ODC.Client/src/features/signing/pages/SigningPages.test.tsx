import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { renderPage } from "@/test/render";
import { makeKeyOwner, resetSigning, signing, signingCommands } from "@/test/signing";
import { SignFilesPage, VerifySignaturePage } from "./SigningPages";

vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

beforeEach(() => {
    resetSigning();
});

/**
 * The hidden file input of the drop zone.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * Opens the verification page.
 * @returns The page.
 */
function renderVerify() {
    return renderPage(<VerifySignaturePage />, { path: "/signing/verify" });
}

describe("SignFilesPage", () => {
    it("offers the signing of local files beside what is supported and how the key stays safe", async () => {
        renderPage(<SignFilesPage />, { path: "/signing" });

        expect(screen.getByRole("heading", { name: "Підписання файлів" })).toBeInTheDocument();
        const tabs = screen.getByRole("navigation", { name: "Інструменти підпису" });
        expect(within(tabs).getByRole("link", { name: "Підписати" })).toHaveAttribute("aria-current", "page");
        expect(within(tabs).getByRole("link", { name: "Перевірити" })).toHaveAttribute("href", "/signing/verify");
        expect(screen.getByText("Що підтримується")).toBeInTheDocument();
        expect(screen.getByText(/ніколи не надсилаються на сервер/)).toBeInTheDocument();
        expect(screen.getByText("Апаратні та хмарні ключі")).toBeInTheDocument();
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
        const check = screen.getByRole("button", { name: "Перевірити" });
        expect(check).toBeDisabled();

        await page.user.upload(fileInput(), [new File(["sig"], "nakaz.pdf.p7s"), new File(["pdf"], "nakaz.pdf")]);
        expect(screen.getByText("nakaz.pdf.p7s, nakaz.pdf")).toBeInTheDocument();
        await page.user.click(check);

        expect(await screen.findByText("Підписи дійсні")).toBeInTheDocument();
        expect(screen.getByText("PAdES · PDF · підписів: 3")).toBeInTheDocument();
        expect(screen.getByText("Файл змінено після останнього підпису")).toBeInTheDocument();
        expect(screen.getByText("1. Шевченко Тарас Григорович")).toBeInTheDocument();
        expect(screen.getByText("2. Ковальчук І.")).toBeInTheDocument();
        expect(screen.getByText("Позначка часу")).toBeInTheDocument();
        expect(screen.getByText("Час підпису (вказаний у документі)")).toBeInTheDocument();
        expect(screen.getByText("Час підпису")).toBeInTheDocument();
        expect(signing.calls).toContainEqual({ command: "verify", files: ["nakaz.pdf.p7s", "nakaz.pdf"] });

        await page.user.click(screen.getByRole("button", { name: "Завантажити nakaz.pdf" }));
        expect(saved.map((file) => file.name)).toEqual(["nakaz.pdf"]);

        // Choosing other files forgets the result.
        await page.user.upload(fileInput(), new File(["x"], "other.p7s"));
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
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
        await page.user.click(screen.getByRole("button", { name: "Перевірити" }));

        const warning = (await screen.findByText("Будову PDF не вдалося перевірити")).closest("[role]");
        expect(warning).toHaveAttribute("role", "alert");
        expect(within(warning as HTMLElement).getByText("PAdES · nakaz.pdf · підписів: 1")).toBeInTheDocument();
        expect(within(warning as HTMLElement).getByText(/браузер не зміг прочитати будову файлу/)).toBeInTheDocument();
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
        expect(screen.queryByText("Файл змінено після останнього підпису")).not.toBeInTheDocument();
        // The signatures the library read are still listed.
        expect(screen.getByText("1. Шевченко Тарас Григорович")).toBeInTheDocument();
    });

    it("reports a file that does not pass and a library that cannot load", async () => {
        signing.verifyFailure = new Error("У файлі не знайдено підписів.");
        const page = renderVerify();
        await page.user.upload(fileInput(), new File(["x"], "plain.p7s"));

        await page.user.click(screen.getByRole("button", { name: "Перевірити" }));
        expect(await screen.findByText("У файлі не знайдено підписів.")).toBeInTheDocument();
        expect(screen.queryByText("Підписи дійсні")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити" })).toBeEnabled();
        page.unmount();
        expect(signingCommands()).toContain("dispose");

        resetSigning();
        signing.initFailure = new Error("Не вдалося завантажити бібліотеку підпису.");
        renderVerify();
        expect(await screen.findByText("Перевірку не пройдено")).toBeInTheDocument();
        expect(screen.getByText("Не вдалося завантажити бібліотеку підпису.")).toBeInTheDocument();
    });
});
