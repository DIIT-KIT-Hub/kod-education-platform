import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { PaperImportedSignatures } from "./PaperImportedSignatures";

/** A signature the server confirmed. */
const valid: Schemas["ImportedSignatureDto"] = {
    signerName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
    organization: null,
    taxId: "******5555",
    issuer: "КНЕДП ДПС",
    serialNumber: "58E2D9E7F900DD6E",
    validFrom: "2026-01-01T00:00:00Z",
    validTo: "2027-01-01T00:00:00Z",
    isSeal: false,
    level: "B-LT",
    signedAt: "2026-11-03T10:00:00Z",
    timeSource: "TimeStamp",
    verdict: "Valid",
    reason: "None",
};

describe("PaperImportedSignatures", () => {
    it("prints what the server confirmed of each signature, and leaves out what is not known", () => {
        renderPage(
            <PaperImportedSignatures
                signatures={[
                    valid,
                    {
                        ...valid,
                        signerName: "ТОВ «Промінь»",
                        serialNumber: "77AA",
                        organization: "ТОВ «Промінь»",
                        isSeal: true,
                        signedAt: null,
                        timeSource: "None",
                        validFrom: null,
                        validTo: null,
                    },
                ]}
            />,
        );

        expect(screen.getByRole("heading", { name: "Підписи, зроблені поза кабінетом" })).toBeInTheDocument();
        expect(screen.getByText("КОВАЛЕНКО МАРІЯ АНДРІЇВНА")).toBeInTheDocument();
        expect(screen.getByText("58E2D9E7F900DD6E")).toBeInTheDocument();
        expect(screen.getByText("Позначка часу, перевірена сервером")).toBeInTheDocument();
        expect(screen.getByText("У файлі немає часу підписання")).toBeInTheDocument();
        expect(screen.getByText("Печатка")).toBeInTheDocument();
        // The time and the term of the second one are unknown: their rows are left out, not empty.
        expect(screen.getAllByText("Час підписання")).toHaveLength(1);
        expect(screen.getAllByText("Строк дії сертифіката")).toHaveLength(1);
        // The number of a taxpayer is not printed.
        expect(screen.queryByText(/5555/)).not.toBeInTheDocument();
    });
});
