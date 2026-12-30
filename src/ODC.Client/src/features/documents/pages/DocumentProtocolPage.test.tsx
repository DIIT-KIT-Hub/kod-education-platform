import { act, screen, within } from "@testing-library/react";
import { describe, expect, it, onTestFinished, vi } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { DocumentProtocolPage } from "./DocumentProtocolPage";

/**
 * What the cabinet keeps of a signature.
 * @param overrides Changed fields.
 * @returns The evidence.
 */
function makeEvidence(overrides: Partial<Schemas["SignatureEvidenceDto"]> = {}): Schemas["SignatureEvidenceDto"] {
    return {
        id: "sig-1",
        userId: "user-2",
        userName: "Коваленко Марія Андріївна",
        format: "CAdES",
        packaging: "Detached",
        level: "XL-CSK",
        certificate: {
            subjectFullName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
            subjectOrganization: null,
            subjectTaxId: null,
            issuerName: "КНЕДП ДПС",
            serialNumber: "58E2D9E7F900DD6E",
            validFrom: "2026-01-01T00:00:00Z",
            validTo: "2027-01-01T00:00:00Z",
        },
        signedAt: "2026-11-03T10:00:00Z",
        timeSource: "TimeStamp",
        receivedAt: "2026-11-03T10:00:05Z",
        check: "Server",
        signedFileSha256: "cd".repeat(32),
        annulmentReason: null,
        annulledAt: null,
        actedFor: null,
        kind: "Signature",
        organizationCode: null,
        organizationName: null,
        ...overrides,
    };
}

/**
 * A protocol.
 * @param overrides Changed fields.
 * @returns The protocol.
 */
function makeProtocol(overrides: Partial<Schemas["DocumentVerificationDto"]> = {}): Schemas["DocumentVerificationDto"] {
    return {
        registrationNumber: "2026/0001",
        title: "Про затвердження графіка відпусток",
        file: {
            fileName: "order.pdf",
            contentType: "application/pdf",
            size: 2048,
            sha256: "ab".repeat(32),
            isPdf: true,
            isTextTruncated: false,
        },
        signatures: [makeEvidence()],
        annulledSignatures: [],
        preparedAt: "2026-11-05T08:00:00Z",
        annexes: [],
        mainDocumentNumber: null,
        international: false,
        importedSignatures: null,
        annulledAt: null,
        annulmentActNumber: null,
        ...overrides,
    };
}

/**
 * Renders the protocol.
 * @returns The rendered page.
 */
function renderProtocol() {
    return renderPage(<DocumentProtocolPage />, { path: "/documents/:id/protocol", url: "/documents/doc-1/protocol" });
}

describe("DocumentProtocolPage", () => {
    it("shows what the server established about a signature and where its time comes from", async () => {
        mockApi("get", "/api/v1/documents/{id}/verification", makeProtocol());
        const { user } = renderProtocol();

        const protocol = within(await screen.findByRole("article", { name: "Протокол перевірки" }));
        expect(protocol.getByText(/підписи повторно не перевірялися/)).toBeInTheDocument();
        expect(protocol.getByRole("heading", { name: "Коваленко Марія Андріївна" })).toBeInTheDocument();
        expect(protocol.getByText("Отримано й перевірено")).toBeInTheDocument();
        expect(protocol.getByText("Кваліфікована позначка часу в підписі, перевірена сервером")).toBeInTheDocument();
        expect(protocol.getByText("КНЕДП ДПС")).toBeInTheDocument();
        expect(protocol.getByText("cd".repeat(32))).toBeInTheDocument();
        expect(protocol.queryByRole("heading", { name: "Анульовані підписи" })).not.toBeInTheDocument();
        expect(protocol.queryByRole("heading", { name: "Документ анульовано" })).not.toBeInTheDocument();

        const open = vi.spyOn(window, "open").mockReturnValue(null);
        onTestFinished(() => open.mockRestore());
        await user.click(screen.getByRole("button", { name: "Друкувати" }));
        expect(open).toHaveBeenCalledWith("/api/v1/documents/doc-1/protocol.pdf?inline=true", "_blank", "noopener,noreferrer");
    });

    it("marks the protocol of an annulled document", async () => {
        mockApi(
            "get",
            "/api/v1/documents/{id}/verification",
            makeProtocol({ annulledAt: "2026-11-20T10:00:00Z", annulmentActNumber: "2026/0009" }),
        );
        renderProtocol();

        const protocol = within(await screen.findByRole("article", { name: "Протокол перевірки" }));
        expect(protocol.getByRole("heading", { name: "Документ анульовано" })).toBeInTheDocument();
        expect(protocol.getByText("За згодою сторін він не чинний з 20.11.2026, 12:00.")).toBeInTheDocument();
        expect(protocol.getByText("Акт про анулювання № 2026/0009")).toBeInTheDocument();
        // The signatures stay in the protocol: the act does not undo them.
        expect(protocol.getByRole("heading", { name: "Коваленко Марія Андріївна" })).toBeInTheDocument();
    });

    it("never says that the server verified a signature an earlier version accepted", async () => {
        mockApi(
            "get",
            "/api/v1/documents/{id}/verification",
            makeProtocol({ signatures: [makeEvidence({ check: "Library", timeSource: "Unknown" })] }),
        );
        renderProtocol();

        const protocol = within(await screen.findByRole("article", { name: "Протокол перевірки" }));
        expect(protocol.getByText("Отримано")).toBeInTheDocument();
        expect(protocol.queryByText("Отримано й перевірено")).not.toBeInTheDocument();
        expect(protocol.getByText("Джерело часу не збережено")).toBeInTheDocument();
    });

    it("names the profile of a document for recipients in the EU", async () => {
        mockApi("get", "/api/v1/documents/{id}/verification", makeProtocol({ international: true }));
        renderProtocol();

        const protocol = within(await screen.findByRole("article", { name: "Протокол перевірки" }));
        expect(protocol.getByText("для ЄС")).toBeInTheDocument();
    });

    it("keeps annulled signatures apart", async () => {
        mockApi(
            "get",
            "/api/v1/documents/{id}/verification",
            makeProtocol({
                signatures: [],
                annulledSignatures: [makeEvidence({ annulmentReason: "FileReplaced", annulledAt: "2026-11-04T10:00:00Z" })],
            }),
        );
        renderProtocol();

        expect(await screen.findByRole("heading", { name: "Анульовані підписи" })).toBeInTheDocument();
        expect(screen.getByText("Чинних підписів немає.")).toBeInTheDocument();
        expect(screen.getByText("Анульовано")).toBeInTheDocument();
    });

    it("keeps the paper when a reload fails, and takes it away only when it is out of reach (R11-E03)", async () => {
        const answers = [json(makeProtocol()), problem(429, "too_many_requests", "Забагато запитів.")];
        mockApi("get", "/api/v1/documents/{id}/verification", () => answers.shift() ?? problem(404, "not_found"));
        const { queryClient } = renderProtocol();
        expect(await screen.findByText("order.pdf")).toBeInTheDocument();

        await act(() => queryClient.invalidateQueries({ queryKey: ["documents"] }));
        expect(await screen.findByText("Забагато запитів.")).toBeInTheDocument();
        expect(screen.getByText("order.pdf")).toBeInTheDocument();

        await act(() => queryClient.invalidateQueries({ queryKey: ["documents"] }));
        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
        expect(screen.queryByText("order.pdf")).not.toBeInTheDocument();
    });

    it("says that a document cannot be found", async () => {
        mockApi("get", "/api/v1/documents/{id}/verification", problem(404, "not_found"));
        renderProtocol();

        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
    });
});
