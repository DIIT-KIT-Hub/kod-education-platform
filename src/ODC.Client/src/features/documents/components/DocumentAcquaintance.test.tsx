import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { makeProfile, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { resetSigning, signing, signingCommands } from "@/test/signing";
import { forgetOpened, markOpened } from "@/features/documents/lib/openedFiles";
import { fileSha256, makeAsked, makeCompletedDocument, makeRound } from "@/features/documents/testing/acquaintance";
import { DocumentAcquaintance } from "./DocumentAcquaintance";

// The worker with the IIT library cannot run in a test: the client is a fake that answers like it (@/test/signing).
vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/** The person who reads the document. */
const reader = makeUser();

/**
 * Mocks what the server tells of the acquaintance.
 * @param changes What differs from nothing at all.
 * @returns The recorded calls.
 */
function mockAcquaintance(changes: Partial<Schemas["DocumentAcquaintanceDto"]> = {}) {
    return mockApi("get", "/api/v1/documents/{id}/acquaintance", { canStart: false, canKeep: false, mine: [], rounds: [], ...changes });
}

/**
 * Shows the section of a document.
 * @param document The document.
 * @returns The rendered page.
 */
function show(document = makeCompletedDocument()) {
    return renderPage(<DocumentAcquaintance document={document} />, { user: reader });
}

/**
 * Notes that the reader opened the file.
 */
function openFile(): void {
    act(() => markOpened(reader.id, "doc-1", fileSha256));
}

/**
 * The open dialog with a title.
 * @param title The title.
 * @returns Queries inside it.
 */
async function dialog(title: string) {
    const heading = await screen.findByRole("heading", { name: title });
    return within(heading.closest("dialog") as HTMLElement);
}

beforeEach(() => {
    forgetOpened();
    resetSigning();
});

describe("DocumentAcquaintance", () => {
    it("asks nothing about a document on its route or an annex", async () => {
        const calls = mockAcquaintance({ canStart: true });
        show(makeCompletedDocument({ status: "InSigning" }));
        show(makeCompletedDocument({ mainDocument: { id: "doc-0", registrationNumber: "2026/0000", title: "Наказ" } }));
        show();

        expect(await screen.findByRole("button", { name: "Ознайомити" })).toBeInTheDocument();
        expect(calls).toHaveLength(1);
    });

    it("lets the person confirm only after the file was opened, and names that file", async () => {
        mockAcquaintance({ mine: [makeAsked({ note: "Набирає чинності з 1 грудня." })] });
        const confirmed = mockApi("post", "/api/v1/documents/{id}/acquaintance", 204);
        const { user } = show();

        const button = await screen.findByRole("button", { name: "Ознайомитися" });
        expect(button).toBeDisabled();
        expect(screen.getByText("Спочатку відкрийте або завантажте файл документа.")).toBeInTheDocument();
        expect(screen.getByText("Набирає чинності з 1 грудня.")).toBeInTheDocument();
        expect(screen.queryByText("Ознайомлення працівників")).not.toBeInTheDocument();

        openFile();
        expect(button).toBeEnabled();
        await user.click(button);
        await user.click((await dialog("Підтвердити ознайомлення?")).getByRole("button", { name: "Підтвердити ознайомлення" }));

        expect(await screen.findByText("Ознайомлення підтверджено")).toBeInTheDocument();
        expect(confirmed.map((call) => call.body)).toEqual([{ roundId: "round-1", fileSha256 }]);
    });

    it("reads the card again when the round no longer asks", async () => {
        const reads = mockAcquaintance({ mine: [makeAsked()] });
        mockApi("post", "/api/v1/documents/{id}/acquaintance", problem(409, "acquaintance_closed", "Ознайомлення вже закрито."));
        const { user } = show();
        const button = await screen.findByRole("button", { name: "Ознайомитися" });
        openFile();
        await user.click(button);
        await user.click((await dialog("Підтвердити ознайомлення?")).getByRole("button", { name: "Підтвердити ознайомлення" }));

        expect(await screen.findByText("Ознайомлення вже закрито.")).toBeInTheDocument();
        await waitFor(() => expect(reads.length).toBeGreaterThan(1));
    });

    it("signs exactly the statement on the screen and releases the key", async () => {
        const text = "Я ознайомився з документом № 2026/0001. Це не підпис документа.";
        const data = btoa(String.fromCharCode(...new TextEncoder().encode(text)));
        mockAcquaintance({ mine: [makeAsked({ requiresSignature: true })] });
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
        const issued = mockApi("post", "/api/v1/documents/{id}/acquaintance/statement", {
            token: "statement-token",
            data,
            expiresAt: "2026-12-25T10:10:00Z",
        });
        const signed = mockApi("post", "/api/v1/documents/{id}/acquaintance/signature", 204);
        const { user } = show();
        const button = await screen.findByRole("button", { name: "Ознайомитися під підпис" });
        openFile();
        await user.click(button);

        const window = await dialog("Ознайомитися під підпис");
        const input = (await window.findByText("Оберіть файл ключа")).closest("label")?.querySelector('input[type="file"]');
        fireEvent.change(input as HTMLInputElement, { target: { files: [new File(["key"], "Key-6.dat")] } });
        await user.type(window.getByLabelText("Пароль ключа"), "secret");
        await user.click(window.getByRole("button", { name: "Зчитати ключ" }));
        await user.click(await window.findByRole("button", { name: "Перейти до заяви" }));

        expect(await window.findByText(text)).toBeInTheDocument();
        expect(issued[0]?.body).toEqual({ roundId: "round-1", fileSha256 });
        const sign = window.getByRole("button", { name: "Підписати заяву" });
        expect(sign).toBeDisabled();
        expect(signingCommands()).not.toContain("sign");

        await user.click(window.getByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
        await user.click(sign);

        expect(await screen.findByText("Ознайомлення підтверджено Вашим підписом")).toBeInTheDocument();
        const call = signing.calls.find((item) => item.command === "sign");
        expect(call).toMatchObject({ format: "CAdES", packaging: "Enveloped", files: [{ text }] });
        expect(signed[0]?.body).toEqual({
            roundId: "round-1",
            token: "statement-token",
            signature: btoa(String.fromCharCode(...signing.signature)),
        });
        expect(signingCommands().lastIndexOf("reset")).toBeGreaterThan(signingCommands().indexOf("sign"));
    });

    it("shows the keeper how far every round is and leads to its sheet", async () => {
        mockAcquaintance({
            canKeep: true,
            canStart: true,
            rounds: [
                makeRound(),
                makeRound({ id: "round-2", state: "Closed", recipients: 5, acknowledged: 5, completedAt: "2026-11-05T08:00:00Z" }),
            ],
        });
        show();

        expect(await screen.findByText("Ознайомилися 187 з 204")).toBeInTheDocument();
        expect(screen.getByRole("progressbar", { name: "Ознайомилися 187 з 204" })).toHaveAttribute("value", "187");
        expect(screen.getByText("Ознайомилися всі")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Лист ознайомлення" }).map((link) => link.getAttribute("href"))).toEqual([
            "/documents/doc-1/acquaintance/round-1",
            "/documents/doc-1/acquaintance/round-2",
        ]);
    });
});
