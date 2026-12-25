import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { CaseEvidence } from "./CaseEvidence";

/** A record stamped once. */
const kept: Schemas["CaseEvidenceDto"] = {
    isEnabled: true,
    state: "Kept",
    firstStampedAt: "2026-12-20T09:00:00Z",
    lastStampedAt: "2026-12-20T09:00:00Z",
    authority: "Служба позначок часу",
    authorityValidUntil: "2028-12-20T09:00:00Z",
    renewalCount: 0,
    renewAt: "2028-09-21T09:00:00Z",
    fileCount: 4,
    digest: "Sha256",
    failure: null,
    failedAt: null,
    nextAttemptAt: null,
};

/** An outcome without a problem. */
const valid: Schemas["CaseEvidenceCheckDto"] = {
    isValid: true,
    problem: null,
    documentNumber: null,
    checkedAt: "2026-12-25T09:00:00Z",
    fileCount: 4,
    stamps: [
        {
            stampedAt: "2026-12-20T09:00:00Z",
            authority: "Служба позначок часу",
            authorityValidUntil: "2028-12-20T09:00:00Z",
            digest: "Sha256",
            coversFiles: true,
        },
    ],
};

/**
 * Renders the card.
 * @param evidence What the server answers.
 * @returns The rendered page and the requests for the evidence.
 */
function renderEvidence(evidence: Partial<Schemas["CaseEvidenceDto"]> = {}) {
    const asked = mockApi("get", "/api/v1/case-files/{id}/evidence", { ...kept, ...evidence });
    return { asked, ...renderPage(<CaseEvidence id="case-1" />, { path: "/", url: "/" }) };
}

describe("CaseEvidence", () => {
    it("shows the stamp and verifies the record", async () => {
        const checks = mockApi("post", "/api/v1/case-files/{id}/evidence/verification", valid);
        const { user } = renderEvidence();

        expect(await screen.findByText("Чинне")).toBeInTheDocument();
        expect(screen.getByText("Служба позначок часу", { selector: "dd" })).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Перевірити свідчення" }));

        expect(await screen.findByText("Свідчення дійсне")).toBeInTheDocument();
        expect(checks).toHaveLength(1);
    });

    it("names the document whose file changed", async () => {
        mockApi("post", "/api/v1/case-files/{id}/evidence/verification", {
            ...valid,
            isValid: false,
            problem: "FileChanged",
            documentNumber: "2026/000007",
            stamps: [],
        });
        const { user } = renderEvidence();

        await user.click(await screen.findByRole("button", { name: "Перевірити свідчення" }));

        const alert = await screen.findByRole("alert");
        expect(alert).toHaveTextContent("Свідчення не підтверджено");
        expect(alert).toHaveTextContent("Документ 2026/000007");
    });

    it("tells why a verification did not run", async () => {
        mockApi("post", "/api/v1/case-files/{id}/evidence/verification", () =>
            problem(409, "evidence_missing", "Свідчення збереження цієї справи ще немає."),
        );
        const { user } = renderEvidence();

        await user.click(await screen.findByRole("button", { name: "Перевірити свідчення" }));

        expect(await screen.findByText("Свідчення збереження цієї справи ще немає.")).toBeInTheDocument();
    });

    it("says why a waiting case is not stamped and offers no verification", async () => {
        renderEvidence({
            state: "Waiting",
            firstStampedAt: null,
            lastStampedAt: null,
            authority: null,
            authorityValidUntil: null,
            renewAt: null,
            fileCount: 0,
            digest: null,
            failure: "AuthorityUnavailable",
            failedAt: "2026-12-25T09:00:00Z",
            nextAttemptAt: "2026-12-25T09:15:00Z",
        });

        expect(await screen.findByText("Служба позначок часу не відповідає.")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перевірити свідчення" })).not.toBeInTheDocument();
    });

    it("shows nothing where cases are not stamped", async () => {
        const { asked } = renderEvidence({ state: "None", isEnabled: false, firstStampedAt: null });

        await waitFor(() => expect(asked).toHaveLength(1));
        expect(screen.queryByRole("heading", { name: "Свідчення збереження" })).not.toBeInTheDocument();
    });
});
