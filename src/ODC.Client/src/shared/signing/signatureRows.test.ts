import { afterEach, describe, expect, it } from "vitest";
import { activateLocale } from "@/shared/i18n/i18n";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import type { KeyOwner, VerifiedSignature, VerifyResult } from "./client";
import type { TextLine } from "./pdfWriter";
import {
    containerName,
    levelTitle,
    protocolDocument,
    protocolFileName,
    signatureRows,
    signerHeading,
    timeRow,
    type SignatureRow,
} from "./signatureRows";

/** The moment of a signature. */
const signedAt = "2026-12-11T09:05:07Z";

/** A signer whose certificate names everything Дія shows. */
const fullSigner: KeyOwner = {
    country: "ua",
    fullName: "Шевченко Тарас Григорович",
    commonName: "Шевченко Тарас",
    organization: "ТОВ «Кобзар»",
    title: "Директор",
    drfo: "1234567899",
    edrpou: "12345678",
    issuer: "КНЕДП ІДД ДПС",
    serial: "5E984D526F82F38F040000000E7E0B00",
    validFrom: null,
    validTo: null,
};

/** A signer whose certificate names only the issuer and the serial. */
const bareSigner: KeyOwner = {
    fullName: "",
    commonName: "",
    organization: null,
    title: null,
    drfo: null,
    edrpou: null,
    issuer: "",
    serial: "",
    validFrom: null,
    validTo: null,
};

/**
 * A verified signature.
 * @param overrides What differs from a qualified CAdES-BES signature of the full signer with its signing time.
 * @returns The signature.
 */
function signature(overrides: Partial<VerifiedSignature> = {}): VerifiedSignature {
    return {
        signer: fullSigner,
        time: signedAt,
        isTimeStamp: false,
        isSignatureTimeStamp: false,
        isClaimed: false,
        level: "BES",
        keyType: "DSTU4145",
        qualified: true,
        qscd: true,
        stamp: false,
        ...overrides,
    };
}

/**
 * A verification.
 * @param overrides What differs from a CAdES detached file with one signature.
 * @returns The result.
 */
function result(overrides: Partial<VerifyResult> = {}): VerifyResult {
    return {
        format: "CAdES",
        container: "p7s",
        packaging: "Detached",
        kind: null,
        asic: null,
        signatures: [signature()],
        content: null,
        ...overrides,
    };
}

/**
 * The rows as "label: value" texts, for comparing whole lists.
 * @param rows The rows.
 * @returns The texts.
 */
function texts(rows: readonly SignatureRow[]): string[] {
    return rows.map((row) => `${row.label}: ${row.value}`);
}

/**
 * The value of the row of a label.
 * @param rows The rows.
 * @param label The label.
 * @returns The row, or undefined.
 */
function rowOf(rows: readonly SignatureRow[], label: string): SignatureRow | undefined {
    return rows.find((row) => row.label === label);
}

/**
 * The text of a protocol line, for comparing whole documents.
 * @param line The line.
 * @returns The text.
 */
function lineText(line: TextLine): string {
    switch (line.kind) {
        case "blank":
            return "";
        case "field":
            return `${line.label}: ${line.value}`;
        case "text":
            return line.bold === true ? `**${line.text}**` : line.text;
        case "title":
            return `# ${line.text}`;
    }
}

afterEach(async () => {
    await activateLocale("uk");
});

describe("containerName", () => {
    it("names CAdES and XAdES by their packaging", () => {
        expect(containerName(result({ format: "CAdES", packaging: "Detached" }))).toBe("Підпис та дані в окремих файлах (CAdES detached)");
        expect(containerName(result({ format: "CAdES", packaging: "Enveloped" }))).toBe("Підпис та дані в одному файлі (CAdES enveloped)");
        expect(containerName(result({ format: "XAdES", packaging: "Detached" }))).toBe("Підпис та дані в окремих файлах (XAdES detached)");
        expect(containerName(result({ format: "XAdES", packaging: "Enveloped" }))).toBe("Підпис та дані в одному файлі (XAdES enveloped)");
    });

    it("names a signed PDF and the two ASiC containers", () => {
        expect(containerName(result({ format: "PAdES", packaging: null }))).toBe("Підписаний PDF-файл (PAdES)");
        expect(containerName(result({ format: "ASiC", asic: "S", kind: "CAdES" }))).toBe("Підпис та дані в архіві (ASiC-S)");
        expect(containerName(result({ format: "ASiC", asic: "E", kind: "XAdES" }))).toBe("Підпис та дані в архіві (розширений) (ASiC-E)");
    });

    it("says it is not determined when the library did not tell", () => {
        expect(containerName(result({ format: "CAdES", packaging: null }))).toBe("Не визначено");
        expect(containerName(result({ format: "CAdES", packaging: undefined }))).toBe("Не визначено");
        expect(containerName(result({ format: "XAdES", packaging: null }))).toBe("Не визначено");
        expect(containerName(result({ format: "ASiC", asic: null }))).toBe("Не визначено");
        expect(containerName(result({ format: "ASiC", asic: undefined }))).toBe("Не визначено");
        expect(containerName(result({ format: "PKCS#7" }))).toBe("Не визначено");
        expect(containerName(result({ format: "" }))).toBe("Не визначено");
    });

    it("speaks English on an English page", async () => {
        await activateLocale("en");
        expect(containerName(result({ format: "PAdES" }))).toBe("Signed PDF file (PAdES)");
        expect(containerName(result({ format: "ASiC", asic: null }))).toBe("Not determined");
    });
});

describe("levelTitle", () => {
    it("names every CAdES level", () => {
        const cades = result({ format: "CAdES" });
        expect(levelTitle(cades, "BES")).toBe("Базовий (CAdES-BES)");
        expect(levelTitle(cades, "T")).toBe("З позначкою часу підпису (CAdES-T)");
        expect(levelTitle(cades, "C")).toBe("З посиланнями на повні дані для перевірки (CAdES-C)");
        expect(levelTitle(cades, "XL")).toBe("З повними даними для перевірки (CAdES-X Long)");
        expect(levelTitle(cades, "XL-CSK")).toBe("З повними даними надавача для перевірки (CAdES-X Long)");
    });

    it("names every baseline level of XAdES and PAdES with the format", () => {
        for (const format of ["XAdES", "PAdES"] as const) {
            const verified = result({ format });
            expect(levelTitle(verified, "B-B")).toBe(`Базовий (${format}-B-B)`);
            expect(levelTitle(verified, "B-T")).toBe(`З позначкою часу підпису (${format}-B-T)`);
            expect(levelTitle(verified, "B-LT")).toBe(`З повними даними для перевірки (${format}-B-LT)`);
            expect(levelTitle(verified, "B-LTA")).toBe(`З повними даними для архівного зберігання (${format}-B-LTA)`);
        }
    });

    it("names the level of the signature inside an ASiC container by its kind", () => {
        expect(levelTitle(result({ format: "ASiC", asic: "S", kind: "CAdES" }), "XL-CSK")).toBe(
            "З повними даними надавача для перевірки (CAdES-X Long)",
        );
        expect(levelTitle(result({ format: "ASiC", asic: "E", kind: "XAdES" }), "B-LT")).toBe(
            "З повними даними для перевірки (XAdES-B-LT)",
        );
        expect(levelTitle(result({ format: "ASiC", asic: "E", kind: null }), "B-LT")).toBe("Не визначено");
        expect(levelTitle(result({ format: "ASiC", asic: "E", kind: undefined }), "BES")).toBe("Не визначено");
    });

    it("says it is not determined for a level the format does not have, or none", () => {
        expect(levelTitle(result({ format: "CAdES" }), "B-LT")).toBe("Не визначено");
        expect(levelTitle(result({ format: "CAdES" }), null)).toBe("Не визначено");
        expect(levelTitle(result({ format: "CAdES" }), undefined)).toBe("Не визначено");
        expect(levelTitle(result({ format: "XAdES" }), "XL")).toBe("Не визначено");
        expect(levelTitle(result({ format: "PAdES" }), null)).toBe("Не визначено");
        expect(levelTitle(result({ format: "PAdES" }), "")).toBe("Не визначено");
        expect(levelTitle(result({ format: "PKCS#7" }), "BES")).toBe("Не визначено");
    });

    it("speaks English on an English page", async () => {
        await activateLocale("en");
        expect(levelTitle(result({ format: "PAdES" }), "B-B")).toBe("Basic (PAdES-B-B)");
    });
});

describe("timeRow", () => {
    it("says the time is missing, as a warning, when the signature has none", () => {
        expect(timeRow(signature({ time: null }))).toEqual({ label: "Час підпису", value: "Відсутній", warning: true });
        expect(timeRow(signature({ time: "", isTimeStamp: true, isSignatureTimeStamp: true }))).toEqual({
            label: "Час підпису",
            value: "Відсутній",
            warning: true,
        });
    });

    it("names a qualified time-stamp of the signature", () => {
        const row = timeRow(signature({ isTimeStamp: true, isSignatureTimeStamp: true, isClaimed: true }));
        expect(row).toEqual({
            label: "Час підпису (підтверджено кваліфікованою позначкою часу для підпису від Надавача)",
            value: formatDateTime(signedAt),
        });
        expect(row.warning).toBeUndefined();
    });

    it("names a qualified time-stamp of the data", () => {
        expect(timeRow(signature({ isTimeStamp: true, isSignatureTimeStamp: false }))).toEqual({
            label: "Час підпису (підтверджено кваліфікованою позначкою часу для даних від Надавача)",
            value: formatDateTime(signedAt),
        });
        expect(timeRow(signature({ isTimeStamp: true, isSignatureTimeStamp: undefined }))).toEqual({
            label: "Час підпису (підтверджено кваліфікованою позначкою часу для даних від Надавача)",
            value: formatDateTime(signedAt),
        });
    });

    it("warns about a time only the document claims", () => {
        expect(timeRow(signature({ isClaimed: true }))).toEqual({
            label: "Час підпису (вказаний у документі, не підтверджено кваліфікованою позначкою часу)",
            value: formatDateTime(signedAt),
            warning: true,
        });
    });

    it("warns about a signing time no time-stamp confirms", () => {
        expect(timeRow(signature())).toEqual({
            label: "Час підпису (не підтверджено кваліфікованою позначкою часу для підпису від Надавача)",
            value: formatDateTime(signedAt),
            warning: true,
        });
    });
});

describe("signerHeading", () => {
    it("names a person's signature and an electronic seal", () => {
        expect(signerHeading(signature(), 0, 1)).toBe("Підписувач");
        expect(signerHeading(signature({ stamp: true }), 0, 1)).toBe("Електронна печатка");
        expect(signerHeading(signature({ stamp: undefined }), 0, 1)).toBe("Підписувач");
    });

    it("numbers the signatures of a file that holds several, from one", () => {
        expect(signerHeading(signature(), 0, 2)).toBe("Підписувач - 1");
        expect(signerHeading(signature({ stamp: true }), 2, 3)).toBe("Електронна печатка - 3");
    });

    it("speaks English on an English page", async () => {
        await activateLocale("en");
        expect(signerHeading(signature(), 1, 2)).toBe("Signer - 2");
        expect(signerHeading(signature({ stamp: true }), 0, 1)).toBe("Electronic seal");
    });
});

describe("signatureRows", () => {
    it("lists every row of a qualified signature in Дія's order", () => {
        const rows = signatureRows(result(), signature(), 0);
        expect(texts(rows)).toEqual([
            "Підписувач: Шевченко Тарас",
            "ПІБ: Шевченко Тарас Григорович",
            "Країна: Україна",
            "РНОКПП: 1234567899",
            "Організація (установа): ТОВ «Кобзар»",
            "Код ЄДРПОУ: 12345678",
            "Посада: Директор",
            `Час підпису (не підтверджено кваліфікованою позначкою часу для підпису від Надавача): ${formatDateTime(signedAt)}`,
            "Хто видав сертифікат: КНЕДП ІДД ДПС",
            "Серійний номер: 5E984D526F82F38F040000000E7E0B00",
            "Алгоритм підпису: ДСТУ 4145",
            "Тип підпису: Кваліфікований",
            "Тип контейнера: Підпис та дані в окремих файлах (CAdES detached)",
            "Рівень підпису: Базовий (CAdES-BES)",
            "Сертифікат: Кваліфікований",
        ]);
        expect(rows.filter((row) => row.warning === true).map((row) => row.label)).toEqual([
            "Час підпису (не підтверджено кваліфікованою позначкою часу для підпису від Надавача)",
        ]);
        expect(rowOf(rows, "Сертифікат")?.warning).toBe(false);
    });

    it("leaves out every row the signature says nothing of", () => {
        const rows = signatureRows(
            result({ format: "PAdES", packaging: null }),
            signature({ signer: bareSigner, time: null, level: null, keyType: null, qualified: null, qscd: null }),
            0,
        );
        expect(texts(rows)).toEqual([
            "Підписувач: ",
            "Час підпису: Відсутній",
            "Тип контейнера: Підписаний PDF-файл (PAdES)",
            "Рівень підпису: Не визначено",
        ]);

        const unnamed = signatureRows(
            result(),
            signature({ signer: bareSigner, qualified: undefined, keyType: undefined, level: undefined }),
            0,
        );
        expect(unnamed.map((row) => row.label)).not.toContain("Тип підпису");
        expect(unnamed.map((row) => row.label)).not.toContain("Сертифікат");
        expect(unnamed.map((row) => row.label)).not.toContain("Алгоритм підпису");
    });

    it("shows the full name as the signer when the certificate has no common name", () => {
        const rows = signatureRows(result(), signature({ signer: { ...fullSigner, commonName: "" } }), 0);
        expect(rows[0]).toEqual({ label: "Підписувач", value: "Шевченко Тарас Григорович" });
        expect(rows[1]).toEqual({ label: "ПІБ", value: "Шевченко Тарас Григорович" });
    });

    it("calls a qualified certificate without a qualified device an advanced signature", () => {
        for (const qscd of [false, null, undefined]) {
            const rows = signatureRows(result(), signature({ qualified: true, qscd }), 0);
            expect(rowOf(rows, "Тип підпису")?.value, String(qscd)).toBe("Удосконалений");
            expect(rowOf(rows, "Сертифікат"), String(qscd)).toEqual({ label: "Сертифікат", value: "Кваліфікований", warning: false });
        }
    });

    it("warns about a certificate that is not qualified", () => {
        const rows = signatureRows(result(), signature({ qualified: false, qscd: true }), 0);
        expect(rowOf(rows, "Тип підпису")?.value).toBe("Удосконалений");
        expect(rowOf(rows, "Сертифікат")).toEqual({ label: "Сертифікат", value: "Некваліфікований", warning: true });
    });

    it("names the algorithm of every key type", () => {
        expect(rowOf(signatureRows(result(), signature({ keyType: "RSA" }), 0), "Алгоритм підпису")?.value).toBe("RSA");
        expect(rowOf(signatureRows(result(), signature({ keyType: "ECDSA" }), 0), "Алгоритм підпису")?.value).toBe("ECDSA");
    });

    it("names the country in the page's language, and keeps a code it cannot name", async () => {
        expect(rowOf(signatureRows(result(), signature({ signer: { ...fullSigner, country: "PL" } }), 0), "Країна")?.value).toBe("Польща");
        // Not a region code: the browser refuses it, the code stays.
        expect(rowOf(signatureRows(result(), signature({ signer: { ...fullSigner, country: "1!" } }), 0), "Країна")?.value).toBe("1!");
        expect(rowOf(signatureRows(result(), signature({ signer: { ...fullSigner, country: null } }), 0), "Країна")).toBeUndefined();
        expect(rowOf(signatureRows(result(), signature({ signer: { ...fullSigner, country: "" } }), 0), "Країна")).toBeUndefined();

        await activateLocale("en");
        expect(rowOf(signatureRows(result(), signature(), 0), "Country")?.value).toBe("Ukraine");
    });

    it("numbers the signers of a file with several signatures", () => {
        const verified = result({ signatures: [signature(), signature({ stamp: true })] });
        expect(signatureRows(verified, signature(), 0)[0]?.label).toBe("Підписувач - 1");
        expect(signatureRows(verified, signature({ stamp: true }), 1)[0]?.label).toBe("Електронна печатка - 2");
    });

    it("names the container and the level of the signature inside an ASiC container", () => {
        const asic = result({ format: "ASiC", asic: "E", kind: "XAdES", packaging: null });
        const rows = signatureRows(asic, signature({ level: "B-LTA", isTimeStamp: true, isSignatureTimeStamp: true }), 0);
        expect(rowOf(rows, "Тип контейнера")?.value).toBe("Підпис та дані в архіві (розширений) (ASiC-E)");
        expect(rowOf(rows, "Рівень підпису")?.value).toBe("З повними даними для архівного зберігання (XAdES-B-LTA)");
        expect(rows.some((row) => row.warning === true)).toBe(false);
    });
});

describe("protocolDocument", () => {
    /** When the protocol was made. */
    const createdAt = new Date(Date.UTC(2026, 11, 11, 9, 30, 0));

    it("writes the protocol of one signature: the time, the files, the result, the rows and the warning", () => {
        const verified = result();
        const document = protocolDocument({
            result: verified,
            signatureFile: { name: "Наказ.pdf.p7s", size: 3072 },
            dataFiles: [{ name: "Наказ.pdf", size: 500 }],
            createdAt,
        });

        expect(document.title).toBe("Протокол створення та перевірки кваліфікованого та удосконаленого електронного підпису");
        expect(document.author).toBe("КОД");
        expect(document.footer).toBe("КОД · перевірено бібліотекою ІІТ у браузері");
        expect(document.lines.map(lineText)).toEqual([
            "# КОД — кабінет організаційних документів",
            "",
            "# ПРОТОКОЛ",
            "# створення та перевірки кваліфікованого та удосконаленого електронного підпису",
            "",
            `Дата та час: ${formatDateTime(createdAt.toISOString())}`,
            "",
            "Назва файлу з підписом: Наказ.pdf.p7s",
            `Розмір файлу з підписом: ${formatFileSize(3072)}`,
            "",
            "**Перевірені файли:**",
            "Назва файлу без підпису: Наказ.pdf",
            `Розмір файлу без підпису: ${formatFileSize(500)}`,
            "",
            "Результат перевірки підпису: Підпис дійсний",
            "",
            ...texts(signatureRows(verified, signature(), 0)),
            "",
            "Увага: час підпису не підтверджено кваліфікованою електронною позначкою часу. Для постійного зберігання електронних даних вона обов'язкова (частина четверта статті 26 Закону України «Про електронну ідентифікацію та електронні довірчі послуги»).",
        ]);
        expect(formatFileSize(3072)).toBe("3 КБ");
    });

    it("lists every signature and every file checked, and leaves the warning out when every time is stamped", () => {
        const stamped = signature({ isTimeStamp: true, isSignatureTimeStamp: true, level: "XL-CSK" });
        const seal = signature({ isTimeStamp: true, stamp: true, signer: { ...fullSigner, commonName: "ТОВ «Кобзар»" } });
        const verified = result({ format: "ASiC", asic: "E", kind: "CAdES", packaging: null, signatures: [stamped, seal] });
        const document = protocolDocument({
            result: verified,
            signatureFile: { name: "Документи.asice", size: 2 * 1024 * 1024 },
            dataFiles: [
                { name: "Наказ.pdf", size: 100 },
                { name: "Додаток.docx", size: 2048 },
            ],
            createdAt,
        });

        const lines = document.lines.map(lineText);
        expect(lines).toContain(`Розмір файлу з підписом: ${formatFileSize(2 * 1024 * 1024)}`);
        expect(lines.filter((line) => line.startsWith("Назва файлу без підпису: "))).toEqual([
            "Назва файлу без підпису: Наказ.pdf",
            "Назва файлу без підпису: Додаток.docx",
        ]);
        expect(lines).toContain("Результат перевірки підпису: Підписи дійсні");
        expect(lines).toContain("Підписувач - 1: Шевченко Тарас");
        expect(lines).toContain("Електронна печатка - 2: ТОВ «Кобзар»");
        expect(lines).toContain("Тип контейнера: Підпис та дані в архіві (розширений) (ASiC-E)");
        expect(lines.some((line) => line.startsWith("Увага:"))).toBe(false);
        // A blank line before each signature.
        const first = lines.indexOf("Підписувач - 1: Шевченко Тарас");
        const second = lines.indexOf("Електронна печатка - 2: ТОВ «Кобзар»");
        expect(lines[first - 1]).toBe("");
        expect(lines[second - 1]).toBe("");
        expect(lines.at(-1)).toBe("Сертифікат: Кваліфікований");
    });

    it("writes no file checked for an enveloped signature without data files", () => {
        const document = protocolDocument({
            result: result({ packaging: "Enveloped" }),
            signatureFile: { name: "Наказ.p7s", size: 10 },
            dataFiles: [],
            createdAt,
        });
        const lines = document.lines.map(lineText);
        expect(lines.some((line) => line.startsWith("Назва файлу без підпису"))).toBe(false);
        expect(lines[lines.indexOf("**Перевірені файли:**") + 1]).toBe("");
    });

    it("says what the result is when the file changed after signing or its structure could not be read", () => {
        const outcome = (verified: VerifyResult) =>
            protocolDocument({ result: verified, signatureFile: { name: "a.pdf", size: 1 }, dataFiles: [], createdAt })
                .lines.map(lineText)
                .find((line) => line.startsWith("Результат перевірки підпису: "));

        expect(outcome(result({ format: "PAdES", changedAfterSigning: true }))).toBe(
            "Результат перевірки підпису: Підписи дійсні, але файл змінено після останнього підпису",
        );
        // An unreadable structure decides nothing, whatever else is known.
        expect(outcome(result({ format: "PAdES", changedAfterSigning: true, structureUnchecked: true }))).toBe(
            "Результат перевірки підпису: Підписи підтверджено бібліотекою, будову PDF не вдалося перевірити",
        );
        expect(outcome(result({ format: "PAdES", changedAfterSigning: false, structureUnchecked: false }))).toBe(
            "Результат перевірки підпису: Підпис дійсний",
        );
    });

    it("writes the protocol in English on an English page", async () => {
        await activateLocale("en");
        const document = protocolDocument({
            result: result({ format: "PAdES", packaging: null, signatures: [signature({ isTimeStamp: true, level: "B-T" })] }),
            signatureFile: { name: "a.pdf", size: 1 },
            dataFiles: [],
            createdAt,
        });
        const lines = document.lines.map(lineText);
        expect(document.title).not.toMatch(/[А-яІіЇїЄєҐґ]/);
        expect(lines.every((line) => !/[А-яІіЇїЄєҐґ]/.test(line.replace(/: .*$/, "")))).toBe(true);
        expect(lines).toContain("Signer: Шевченко Тарас");
    });
});

describe("protocolFileName", () => {
    it("names the protocol after the signed file without its extension", () => {
        expect(protocolFileName("Наказ про відпустку.pdf")).toBe("Наказ про відпустку_Validation_Report.pdf");
        expect(protocolFileName("Документи.asice")).toBe("Документи_Validation_Report.pdf");
        expect(protocolFileName("архів.tar.gz")).toBe("архів.tar_Validation_Report.pdf");
    });

    it("keeps a name without an extension, or whose only dot starts it", () => {
        expect(protocolFileName("Наказ")).toBe("Наказ_Validation_Report.pdf");
        expect(protocolFileName(".profile")).toBe(".profile_Validation_Report.pdf");
    });

    it("falls back to a plain name for an empty one", () => {
        expect(protocolFileName("")).toBe("signature_Validation_Report.pdf");
    });
});
