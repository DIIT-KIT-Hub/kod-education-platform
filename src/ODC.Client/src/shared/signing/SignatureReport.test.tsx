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
        expect(within(seal).getByText("Некваліфікований", { selector: "span" })).toBeInTheDocument();
        expect(within(seal).getByText(formatDateTime("2026-12-11T09:05:07Z"), { selector: "span" })).toBeInTheDocument();
    });

    it("lists many signers in a short line and shows the whole of one at a time in a slider", async () => {
        const names = ["Перший Підписант", "Другий Підписант", "Третій Підписант"];
        const signatures = names.map((fullName, index) =>
            signature({
                signer: { ...makeKeyOwner(), fullName },
                time: `2026-12-1${index + 1}T09:00:00Z`,
                isSignatureTimeStamp: index !== 1,
            }),
        );
        const { user } = renderPage(<SignatureReport input={input({ result: { ...input().result, signatures } })} />, { user: null });

        expect(screen.getByText("Підписи у файлі: 3")).toBeInTheDocument();
        const line = screen.getAllByRole("listitem").map((item) => within(item).getByRole("button"));
        expect(line.map((button) => button.textContent)).toEqual([
            `1Перший Підписант${formatDateTime("2026-12-11T09:00:00Z")}`,
            `2Другий Підписант${formatDateTime("2026-12-12T09:00:00Z")}`,
            `3Третій Підписант${formatDateTime("2026-12-13T09:00:00Z")}`,
        ]);
        // The second signature's time no time-stamp confirms: its line and its card say there is something to note.
        expect(within(line[1] as HTMLElement).getByRole("img", { name: "Є зауваження" })).toBeInTheDocument();
        expect(line[0]).toHaveAttribute("aria-current", "true");
        expect(screen.getByText("1 з 3")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Попередній підпис" })).toBeDisabled();

        // Every card is there for the slider; only the current one takes part.
        const second = screen.getByRole("region", { name: "Другий Підписант" });
        expect(second).toHaveAttribute("inert");
        expect(within(second).getByText("Є зауваження")).toBeInTheDocument();

        await user.click(line[1] as HTMLElement);
        expect(screen.getByText("2 з 3")).toBeInTheDocument();
        expect(line[1]).toHaveAttribute("aria-current", "true");
        expect(second).not.toHaveAttribute("inert");

        await user.click(screen.getByRole("button", { name: "Наступний підпис" }));
        expect(screen.getByText("3 з 3")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Наступний підпис" })).toBeDisabled();
        await user.click(screen.getByRole("button", { name: "Попередній підпис" }));
        expect(screen.getByText("2 з 3")).toBeInTheDocument();
    });

    it("pages hundreds of signers, draws only the cards in reach and keeps the warnings in sight", async () => {
        const signatures = Array.from({ length: 300 }, (_, index) =>
            signature({
                signer: { ...makeKeyOwner(), fullName: `Підписант Номер${index + 1}` },
                isSignatureTimeStamp: index !== 41 && index !== 250,
            }),
        );
        const { user } = renderPage(<SignatureReport input={input({ result: { ...input().result, signatures } })} />, { user: null });
        const numbers = () => screen.getAllByRole("listitem").map((item) => Number(/^\d+(?=Підписант)/.exec(item.textContent ?? "")?.[0]));
        const cards = () => screen.getAllByRole("region").map((card) => card.getAttribute("aria-label"));

        expect(screen.getByText("Підписи у файлі: 300")).toBeInTheDocument();
        expect(numbers()).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        expect(cards()).toEqual(["Підписант Номер1", "Підписант Номер2"]);

        // The arrow past the last row of a page turns the page of the line.
        await user.click(screen.getByRole("button", { name: /Номер10/ }));
        await user.click(screen.getByRole("button", { name: "Наступний підпис" }));
        expect(screen.getByText("11 з 300")).toBeInTheDocument();
        expect(numbers()).toEqual([11, 12, 13, 14, 15, 16, 17, 18, 19, 20]);
        expect(cards()).toEqual(["Підписант Номер10", "Підписант Номер11", "Підписант Номер12"]);

        // Turning the pages of the line leaves the card.
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getByText("21–30 з 300")).toBeInTheDocument();
        expect(screen.getByText("11 з 300")).toBeInTheDocument();

        // The two signatures to look at are pages away: a filter gathers them.
        const warned = screen.getByRole("button", { name: "Із зауваженнями: 2" });
        await user.click(warned);
        expect(warned).toHaveAttribute("aria-pressed", "true");
        expect(numbers()).toEqual([42, 251]);
        await user.click(screen.getByRole("button", { name: /Номер251/ }));
        expect(screen.getByText("251 з 300")).toBeInTheDocument();

        // The next signature is none of them, so the whole line is back at its page.
        await user.click(screen.getByRole("button", { name: "Наступний підпис" }));
        expect(warned).toHaveAttribute("aria-pressed", "false");
        expect(numbers()[1]).toBe(252);

        const search = screen.getByRole("searchbox", { name: "Прізвище або ім'я" });
        await user.type(search, "номер30{Enter}");
        await waitFor(() => expect(numbers()).toEqual([30, 300]));
        await user.type(search, "x{Enter}");
        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
    });

    it("shows one signature as its card alone", () => {
        renderPage(<SignatureReport input={input()} />, { user: null });
        expect(screen.getByRole("region", { name: "Шевченко Тарас Григорович" })).not.toHaveAttribute("inert");
        expect(screen.queryByText(/Підписи у файлі/)).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Наступний підпис" })).not.toBeInTheDocument();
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
