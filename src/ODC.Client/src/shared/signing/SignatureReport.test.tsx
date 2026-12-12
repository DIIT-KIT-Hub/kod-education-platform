import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { captureDownloads } from "@/test/downloads";
import { renderPage } from "@/test/render";
import { makeKeyOwner } from "@/test/signing";
import type { VerifiedSignature } from "./client";
import type { TextDocument } from "./pdfWriter";
import { SignatureReport } from "./SignatureReport";
import type { ProtocolInput } from "./signatureRows";

/** The stand-in writer: the documents it was asked for, and whether it fails. */
const writer = vi.hoisted(() => ({ written: [] as TextDocument[], fails: false }));

vi.mock("./pdfWriter", () => ({
    buildTextPdf: (document: TextDocument) => {
        writer.written.push(document);
        return writer.fails
            ? Promise.reject(new Error("The font could not be loaded."))
            : Promise.resolve(new Uint8Array([0x25, 0x50, 0x44, 0x46]));
    },
}));

/**
 * A verified signature.
 * @param overrides What differs from a qualified signature with no time-stamp.
 * @returns The signature.
 */
function signature(overrides: Partial<VerifiedSignature> = {}): VerifiedSignature {
    return {
        signer: makeKeyOwner(),
        time: "2026-12-11T09:05:07Z",
        isTimeStamp: false,
        isClaimed: false,
        level: "BES",
        keyType: "DSTU4145",
        qualified: true,
        qscd: true,
        ...overrides,
    };
}

/**
 * What a report is made of.
 * @param overrides What differs from one CAdES detached signature of one file.
 * @returns The input.
 */
function input(overrides: Partial<ProtocolInput> = {}): ProtocolInput {
    return {
        result: { format: "CAdES", container: "p7s", packaging: "Detached", signatures: [signature()], content: null },
        signatureFile: { name: "Наказ.pdf.p7s", size: 2048 },
        dataFiles: [{ name: "Наказ.pdf", size: 1024 }],
        createdAt: new Date(Date.UTC(2026, 11, 11, 9, 30)),
        ...overrides,
    };
}

beforeEach(() => {
    writer.written.length = 0;
    writer.fails = false;
});

describe("SignatureReport", () => {
    it("shows the rows of every signature, the warnings marked", () => {
        const second = signature({ signer: { ...makeKeyOwner(), fullName: "", commonName: "ТОВ Приклад" }, stamp: true, qualified: false });
        renderPage(<SignatureReport input={input({ result: { ...input().result, signatures: [signature(), second] } })} />, { user: null });

        const first = screen.getByRole("region", { name: "Шевченко Тарас Григорович" });
        expect(within(first).getByText("Підписувач - 1")).toBeInTheDocument();
        expect(within(first).getByText("Підпис та дані в окремих файлах (CAdES detached)")).toBeInTheDocument();
        expect(within(first).getByText("Базовий (CAdES-BES)")).toBeInTheDocument();

        // A qualified certificate is no warning.
        expect(
            within(first)
                .getAllByText("Кваліфікований")
                .map((element) => element.tagName),
        ).not.toContain("SPAN");

        const seal = screen.getByRole("region", { name: "ТОВ Приклад" });
        expect(within(seal).getByText("Електронна печатка - 2")).toBeInTheDocument();
        // A certificate that is not qualified is a warning; so is a time no time-stamp confirms.
        expect(within(seal).getByText("Удосконалений", { selector: "span" })).toBeInTheDocument();
        expect(within(seal).getByText(formatDateTime("2026-12-11T09:05:07Z"), { selector: "span" })).toBeInTheDocument();
    });

    it("downloads the protocol named after the one signed file", async () => {
        const saved = captureDownloads();
        const { user } = renderPage(<SignatureReport input={input()} />, { user: null });

        const button = screen.getByRole("button", { name: "Завантажити протокол Наказ_Validation_Report.pdf" });
        expect(button).toHaveTextContent(
            `Протокол створення та перевірки кваліфікованого та удосконаленого електронного підпису від ${formatDate("2026-12-11T09:30:00.000Z")}`,
        );
        await user.click(button);

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.name).toBe("Наказ_Validation_Report.pdf");
        expect(writer.written).toHaveLength(1);
        expect(writer.written[0]?.lines.some((line) => line.kind === "field" && line.value === "Наказ.pdf.p7s")).toBe(true);
        await waitFor(() => expect(button).toBeEnabled());
    });

    it("names the protocol after the signature file when it covers several files or none", () => {
        const several = renderPage(
            <SignatureReport
                input={input({
                    signatureFile: { name: "Документи.asice", size: 4096 },
                    dataFiles: [
                        { name: "a.pdf", size: 1 },
                        { name: "b.pdf", size: 2 },
                    ],
                })}
            />,
            { user: null },
        );
        expect(screen.getByRole("button", { name: "Завантажити протокол Документи_Validation_Report.pdf" })).toBeInTheDocument();
        several.unmount();

        renderPage(<SignatureReport input={input({ signatureFile: { name: "Наказ.p7s", size: 10 }, dataFiles: [] })} />, { user: null });
        expect(screen.getByRole("button", { name: "Завантажити протокол Наказ_Validation_Report.pdf" })).toBeInTheDocument();
    });

    it("says so when the protocol cannot be written", async () => {
        writer.fails = true;
        const saved = captureDownloads();
        const { user } = renderPage(<SignatureReport input={input()} />, { user: null });

        const button = screen.getByRole("button", { name: "Завантажити протокол Наказ_Validation_Report.pdf" });
        await user.click(button);

        expect(await screen.findByText("Не вдалося створити протокол.")).toBeInTheDocument();
        expect(saved).toEqual([]);
        await waitFor(() => expect(button).toBeEnabled());
    });
});
