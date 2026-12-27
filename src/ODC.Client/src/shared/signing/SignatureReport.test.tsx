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

/**
 * The rows of the sheet.
 * @returns The list items.
 */
function rows(): HTMLElement[] {
    return screen.queryAllByRole("listitem");
}

/**
 * The part of a row that is always shown.
 * @param row The row.
 * @returns The summary.
 */
function lineOf(row: HTMLElement | undefined): HTMLElement {
    return row?.querySelector("summary") as HTMLElement;
}

/**
 * Whether a row is unfolded.
 * @param row The row.
 * @returns True for an open one.
 */
function isOpen(row: HTMLElement): boolean {
    return row.querySelector("details")?.open === true;
}

/**
 * The people of the rows shown now.
 * @returns The names.
 */
function names(): (string | undefined)[] {
    return rows().map((row) => /Підписант Номер\d+/.exec(row.textContent ?? "")?.[0]);
}

beforeEach(() => {
    writer.written.length = 0;
    writer.fails = false;
});

describe("SignatureReport", () => {
    it("lists the signatures as rows that unfold in place, the warnings marked", async () => {
        const signatures = [
            signature({ isSignatureTimeStamp: true }),
            signature({
                signer: { ...makeKeyOwner(), fullName: "", commonName: "ТОВ Приклад", organization: "ТОВ Приклад" },
                stamp: true,
                qualified: false,
            }),
            signature({ signer: { ...makeKeyOwner(), fullName: "Третій Підписант" }, time: null }),
        ];
        const { user } = renderPage(<SignatureReport input={input({ result: { ...input().result, signatures } })} />, { user: null });

        expect(screen.getByRole("region", { name: "Підписи у файлі: 3" })).toBeInTheDocument();
        const [first, seal, third] = rows() as [HTMLElement, HTMLElement, HTMLElement];
        expect(lineOf(first)).toHaveTextContent(`1ШТШевченко Тарас Григорович КОД${formatDateTime("2026-12-11T09:05:07Z")}`);
        expect(within(lineOf(first)).queryByText("Є зауваження")).not.toBeInTheDocument();
        // An organization that is the name itself is not said twice.
        expect(within(lineOf(seal)).getAllByText("ТОВ Приклад")).toHaveLength(1);
        expect(within(lineOf(seal)).getByText("Є зауваження")).toBeInTheDocument();
        expect(lineOf(third)).toHaveTextContent("Час не вказано");

        // Every row starts folded; several may stand open to be compared.
        expect(rows().map(isOpen)).toEqual([false, false, false]);
        await user.click(lineOf(first));
        await user.click(lineOf(seal));
        expect(rows().map(isOpen)).toEqual([true, true, false]);

        expect(within(first).getByText("Підпис та дані в окремих файлах (CAdES detached)")).toBeInTheDocument();
        expect(within(first).getByText("Базовий (CAdES-BES)")).toBeInTheDocument();
        // The first row would only repeat the name; a seal's says that it is one.
        expect(within(first).queryByText(/^Підписувач/)).not.toBeInTheDocument();
        expect(within(seal).getByText("Електронна печатка - 2")).toBeInTheDocument();

        // A qualified certificate and a confirmed time are no warnings; the opposite is marked by a sign, not by colour alone.
        expect(first.querySelector("dd svg")).toBeNull();
        const marked = [...seal.querySelectorAll("dd")].filter((fact) => fact.querySelector("svg")).map((fact) => fact.textContent);
        expect(marked).toEqual([formatDateTime("2026-12-11T09:05:07Z"), "Некваліфікований"]);
    });

    it("pages hundreds of signatures, finds a person and gathers the warnings", async () => {
        const signatures = Array.from({ length: 300 }, (_, index) =>
            signature({
                signer: { ...makeKeyOwner(), fullName: `Підписант Номер${index + 1}`, organization: index === 6 ? "Коледж" : null },
                isSignatureTimeStamp: index !== 41 && index !== 250,
            }),
        );
        const { user } = renderPage(<SignatureReport input={input({ result: { ...input().result, signatures } })} />, { user: null });

        expect(names()).toEqual(Array.from({ length: 10 }, (_, index) => `Підписант Номер${index + 1}`));
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getByText("11–20 з 300")).toBeInTheDocument();
        expect(names()[0]).toBe("Підписант Номер11");

        // The two signatures to look at are pages away: a filter gathers them, each with its number in the file.
        const warned = screen.getByRole("button", { name: "Із зауваженнями: 2" });
        await user.click(warned);
        expect(warned).toHaveAttribute("aria-pressed", "true");
        expect(names()).toEqual(["Підписант Номер42", "Підписант Номер251"]);
        expect(lineOf(rows()[1])).toHaveTextContent(/^251/);
        await user.click(warned);
        expect(names()).toHaveLength(10);

        const search = screen.getByRole("searchbox", { name: "Прізвище або організація" });
        await user.type(search, "номер30{Enter}");
        await waitFor(() => expect(names()).toEqual(["Підписант Номер30", "Підписант Номер300"]));
        await user.clear(search);
        await user.type(search, "коледж{Enter}");
        await waitFor(() => expect(names()).toEqual(["Підписант Номер7"]));
        await user.type(search, "x{Enter}");
        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
    });

    it("opens where the person's own signature stands and marks the last one they made", () => {
        const signatures = Array.from({ length: 25 }, (_, index) =>
            signature({
                signer: { ...makeKeyOwner(), fullName: `Підписант Номер${index + 1}`, serial: index === 2 || index === 13 ? "OWN" : "0A" },
            }),
        );
        renderPage(<SignatureReport input={input({ result: { ...input().result, signatures } })} ownSerial="OWN" />, { user: null });

        expect(screen.getByText("11–20 з 25")).toBeInTheDocument();
        const own = rows().filter((row) => within(row).queryByText("Ваш підпис"));
        expect(own).toHaveLength(1);
        expect(lineOf(own[0])).toHaveTextContent(/^14/);
    });

    it("shows a single signature whole, with nothing to unfold", () => {
        renderPage(<SignatureReport input={input()} />, { user: null });
        expect(screen.getByRole("region", { name: "Підпис у файлі" })).toBeInTheDocument();
        expect(screen.getByText("Базовий (CAdES-BES)")).toBeVisible();
        expect(document.querySelector("details")).toBeNull();
        expect(screen.queryByText("Ваш підпис")).not.toBeInTheDocument();
        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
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
        await waitFor(() => expect(button).not.toHaveAttribute("aria-disabled"));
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

        expect(await screen.findByText("Не вдалося створити протокол. Спробуйте ще раз.")).toBeInTheDocument();
        expect(saved).toEqual([]);
        await waitFor(() => expect(button).not.toHaveAttribute("aria-disabled"));
    });
});
