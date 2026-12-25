import { screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { VerifyDocumentPage } from "./VerifyDocumentPage";

/** The digest the browser computes in these tests. */
const digest = vi.hoisted(() => ({ value: "", calls: 0 }));

vi.mock("@/shared/signing/formats", async (original) => ({
    ...(await original<typeof import("@/shared/signing/formats")>()),
    sha256: () => {
        digest.calls++;
        return Promise.resolve(digest.value);
    },
}));

/** The registered checksum. */
const registered = "ab".repeat(32);

beforeEach(() => {
    digest.value = registered;
    digest.calls = 0;
});

/**
 * What the public endpoint answers.
 * @param overrides Changed fields.
 * @returns The document.
 */
function makeVerified(overrides: Partial<Schemas["VerifiedDocumentDto"]> = {}): Schemas["VerifiedDocumentDto"] {
    return {
        organizationName: "Фонд розвитку",
        registrationNumber: "2026/0001",
        registeredAt: "2026-11-01T09:30:00Z",
        typeName: "Наказ",
        state: "Signed",
        fileSha256: registered,
        fileSize: 4,
        signatures: [
            {
                signerName: "Коваленко Марія Андріївна",
                role: "Sign",
                signedAt: "2026-11-03T10:00:00Z",
                certificateIssuer: "КНЕДП ДПС",
                certificateSerialNumber: "58E2D9E7F900DD6E",
                level: "B-LT",
                verifiedByServer: true,
            },
        ],
        annulledSignatures: 0,
        annexes: [],
        mainDocumentNumber: null,
        isImported: false,
        importedSignatures: [],
        annulledAt: null,
        ...overrides,
    };
}

/**
 * Renders the page of a code for a visitor.
 * @param url The address.
 * @returns The rendered page.
 */
function renderCode(url = "/verify/ORG-0123") {
    return renderPage(<VerifyDocumentPage />, { path: "/verify/:code?", url, user: null });
}

/**
 * Chooses a file of the visitor.
 * @param rendered The rendered page.
 * @param content The content.
 */
async function choose({ user, container }: ReturnType<typeof renderCode>, content: string): Promise<void> {
    const input = container.querySelector<HTMLInputElement>("input[type=file]");
    expect(input).not.toBeNull();
    await user.upload(input as HTMLInputElement, new File([content], "order.pdf", { type: "application/pdf" }));
}

describe("VerifyDocumentPage", () => {
    it("shows a visitor the facts of the document and its signatures", async () => {
        const calls = mockApi("get", "/api/v1/verification/{code}", makeVerified());
        renderCode();

        expect(await screen.findByRole("heading", { name: "Документ № 2026/0001" })).toBeInTheDocument();
        expect(screen.getAllByText("Фонд розвитку").length).toBeGreaterThan(0);
        expect(screen.getByText("Документ чинний: його підписали всі")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Коваленко Марія Андріївна" })).toBeInTheDocument();
        expect(screen.getByText("Перевірено")).toBeInTheDocument();
        expect(screen.getByText("B-LT (з даними для тривалої перевірки)")).toBeInTheDocument();
        expect(screen.getByText(registered)).toBeInTheDocument();
        expect(calls).toHaveLength(1);
    });

    it("says that a document is not in force and that a signature was not verified", async () => {
        const [signature] = makeVerified().signatures;
        mockApi(
            "get",
            "/api/v1/verification/{code}",
            makeVerified({
                state: "NotInForce",
                signatures: signature ? [{ ...signature, verifiedByServer: false }] : [],
                annulledSignatures: 2,
            }),
        );
        renderCode();

        expect(await screen.findByText("Документ не чинний")).toBeInTheDocument();
        expect(screen.getByText("Не перевірено")).toBeInTheDocument();
        expect(screen.getByText("Анульовано підписів після змін документа: 2")).toBeInTheDocument();
    });

    it("says that a document was annulled and since when", async () => {
        mockApi("get", "/api/v1/verification/{code}", makeVerified({ state: "Annulled", annulledAt: "2026-11-20T10:00:00Z" }));
        renderCode();

        const alert = await screen.findByRole("alert");
        expect(alert).toHaveTextContent("Документ анульовано за згодою сторін");
        expect(screen.getByText("Анульовано")).toBeInTheDocument();
        expect(screen.getByText("20.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.queryByText("Документ чинний: його підписали всі")).not.toBeInTheDocument();
    });

    it("recognizes the same file without sending it anywhere", async () => {
        const calls = mockApi("get", "/api/v1/verification/{code}", makeVerified());
        const rendered = renderCode();
        await screen.findByRole("heading", { name: "Перевірте свій файл" });

        await choose(rendered, "same");

        expect(await screen.findByText("Це той самий файл")).toBeInTheDocument();
        expect(calls).toHaveLength(1);
    });

    it("tells a file with another checksum", async () => {
        mockApi("get", "/api/v1/verification/{code}", makeVerified());
        digest.value = "cd".repeat(32);
        const rendered = renderCode();
        await screen.findByRole("heading", { name: "Перевірте свій файл" });

        await choose(rendered, "diff");

        expect(await screen.findByText("Файл відрізняється")).toBeInTheDocument();
        expect(digest.calls).toBe(1);
    });

    it("does not read a file of another size", async () => {
        mockApi("get", "/api/v1/verification/{code}", makeVerified());
        const rendered = renderCode();
        await screen.findByRole("heading", { name: "Перевірте свій файл" });

        await choose(rendered, "a longer file");

        expect(await screen.findByText("Файл відрізняється")).toBeInTheDocument();
        expect(digest.calls).toBe(0);
    });

    it("says that nothing is found and asks for the code again", async () => {
        mockApi("get", "/api/v1/verification/{code}", problem(404, "verification_not_found"));
        renderCode();

        expect(await screen.findByRole("heading", { name: "Документ не знайдено" })).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Код або адреса з аркуша" })).toBeInTheDocument();
    });

    it("says how long to wait after too many requests", async () => {
        mockApi(
            "get",
            "/api/v1/verification/{code}",
            new Response(JSON.stringify({ title: "Забагато", status: 429, code: "too_many_requests" }), {
                status: 429,
                headers: { "Content-Type": "application/problem+json", "Retry-After": "120" },
            }),
        );
        renderCode();

        expect(await screen.findByRole("heading", { name: "Забагато перевірок" })).toBeInTheDocument();
        expect(screen.getByText(/через 2 хв/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Спробувати ще раз" })).toBeEnabled();
    });

    it("never takes a failure of the server for an invalid document", async () => {
        mockApi("get", "/api/v1/verification/{code}", problem(503, "organization_unavailable"));
        renderCode();

        expect(await screen.findByRole("heading", { name: "Не вдалося перевірити документ" })).toBeInTheDocument();
        expect(screen.getByText(/Це не означає, що документ недійсний/)).toBeInTheDocument();
    });

    it("opens the document of a typed address", async () => {
        const calls = mockApi("get", "/api/v1/verification/{code}", makeVerified());
        const { user, router } = renderCode("/verify");

        const field = await screen.findByRole("textbox", { name: "Код або адреса з аркуша" });
        await user.click(screen.getByRole("button", { name: "Перевірити" }));
        expect(await screen.findByText("Введіть код.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await user.type(field, " https://odc.test/verify/ORG-0123 4567 ");
        await user.click(screen.getByRole("button", { name: "Перевірити" }));

        await waitFor(() => expect(router.state.location.pathname).toBe("/verify/ORG-01234567"));
        expect(await screen.findByRole("heading", { name: "Документ № 2026/0001" })).toBeInTheDocument();
    });

    it("lists the annexes by number and checksum, each with a page of its own", async () => {
        const annex = {
            registrationNumber: "2026/0001/1",
            fileSha256: "cd".repeat(32),
            fileSize: 10,
            signatureCount: 1,
            verificationAddress: "https://odc.test/verify/ORG-ANNEX",
        };
        mockApi("get", "/api/v1/verification/{code}", makeVerified({ annexes: [annex] }));
        renderCode();

        expect(await screen.findByRole("heading", { name: "Додаток № 2026/0001/1" })).toBeInTheDocument();
        expect(screen.getByText("cd".repeat(32))).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Перевірити додаток № 2026/0001/1" })).toHaveAttribute("href", annex.verificationAddress);
    });

    it("never says that everybody signed a document that was imported", async () => {
        mockApi(
            "get",
            "/api/v1/verification/{code}",
            makeVerified({
                isImported: true,
                signatures: [],
                importedSignatures: [
                    {
                        signerName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
                        signedAt: "2026-11-03T10:00:00Z",
                        timeSource: "SignatureAttribute",
                        certificateIssuer: "КНЕДП ДПС",
                        certificateSerialNumber: "58E2D9E7F900DD6E",
                        level: "B-B",
                        verdict: "ValidNoTimeProof",
                        reason: "None",
                    },
                ],
            }),
        );
        renderCode();

        expect(await screen.findByText("Документ підписали поза кабінетом")).toBeInTheDocument();
        expect(screen.getByText("Дійсний, час не доведено")).toBeInTheDocument();
        expect(screen.queryByText("Документ чинний: його підписали всі")).not.toBeInTheDocument();
        expect(screen.queryByText("Перевірено")).not.toBeInTheDocument();
    });
});
