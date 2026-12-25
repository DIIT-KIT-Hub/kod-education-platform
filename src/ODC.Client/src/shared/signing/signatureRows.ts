import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { formatDateTime, formatFileSize, formattingLocale } from "@/shared/i18n/format";
import { keyTypeName } from "./certificates";
import type { VerifiedSignature, VerifyResult } from "./client";
import type { TextDocument, TextLine } from "./pdfWriter";

/**
 * What a verification tells about each signature, in the words and the order of Дія's result and its protocol
 * («ПРОТОКОЛ створення та перевірки кваліфікованого та удосконаленого електронного підпису»): the signer, the time and
 * what confirms it, the certificate, the algorithm, the type of signature and of container and the level.
 */

/** One row about a signature. */
export interface SignatureRow {
    /** The label (Дія's). */
    readonly label: string;
    /** The value. */
    readonly value: string;
    /** Whether the row warns (a time no qualified time-stamp confirms, no time, a certificate that is not qualified). */
    readonly warning?: boolean;
}

/**
 * The type of container as Дія names it («Підпис та дані в окремих файлах (CAdES detached)», «Підписаний PDF-файл
 * (PAdES)», «Підпис та дані в архіві (розширений) (ASiC-E)»…).
 * @param result The verification.
 * @returns The name.
 */
export function containerName(result: VerifyResult): string {
    switch (result.format) {
        case "CAdES":
            if (result.packaging === "Detached") {
                return i18n._(msg`Підпис та дані в окремих файлах (CAdES detached)`);
            }

            return result.packaging === "Enveloped" ? i18n._(msg`Підпис та дані в одному файлі (CAdES enveloped)`) : unknown();
        case "XAdES":
            if (result.packaging === "Detached") {
                return i18n._(msg`Підпис та дані в окремих файлах (XAdES detached)`);
            }

            return result.packaging === "Enveloped" ? i18n._(msg`Підпис та дані в одному файлі (XAdES enveloped)`) : unknown();
        case "PAdES":
            return i18n._(msg`Підписаний PDF-файл (PAdES)`);
        case "ASiC":
            if (result.asic === "S") {
                return i18n._(msg`Підпис та дані в архіві (ASiC-S)`);
            }

            return result.asic === "E" ? i18n._(msg`Підпис та дані в архіві (розширений) (ASiC-E)`) : unknown();
        default:
            return unknown();
    }
}

/**
 * The level of a signature as Дія names it («Базовий (CAdES-BES)», «З повними даними для перевірки (PAdES-B-LT)»…).
 * @param result The verification (the format, and the kind of signature inside an ASiC container).
 * @param level The level the library read («XL-CSK», «T», «B-LT»…).
 * @returns The name.
 */
export function levelTitle(result: VerifyResult, level: string | null | undefined): string {
    const kind = result.format === "ASiC" ? result.kind : result.format;
    if (kind === "CAdES") {
        switch (level) {
            case "BES":
                return i18n._(msg`Базовий (CAdES-BES)`);
            case "T":
                return i18n._(msg`З позначкою часу підпису (CAdES-T)`);
            case "C":
                return i18n._(msg`З посиланнями на повні дані для перевірки (CAdES-C)`);
            case "XL":
                return i18n._(msg`З повними даними для перевірки (CAdES-X Long)`);
            case "XL-CSK":
                return i18n._(msg`З повними даними надавача для перевірки (CAdES-X Long)`);
            default:
                return unknown();
        }
    }

    if (kind !== "XAdES" && kind !== "PAdES") {
        return unknown();
    }

    const name = `${kind}-${level ?? ""}`;
    switch (level) {
        case "B-B":
            return i18n._(msg`Базовий (${name})`);
        case "B-T":
            return i18n._(msg`З позначкою часу підпису (${name})`);
        case "B-LT":
            return i18n._(msg`З повними даними для перевірки (${name})`);
        case "B-LTA":
            return i18n._(msg`З повними даними для архівного зберігання (${name})`);
        default:
            return unknown();
    }
}

/**
 * The time of a signature and what confirms it, as Дія says it: a qualified time-stamp of the signature, one of the
 * data, nothing (the signing-time attribute only, in red), the time the document claims, or no time at all.
 * @param signature The signature.
 * @returns The row.
 */
export function timeRow(signature: VerifiedSignature): SignatureRow {
    if (!signature.time) {
        return { label: i18n._(msg`Час підпису`), value: i18n._(msg`Відсутній`), warning: true };
    }

    const value = formatDateTime(signature.time);
    if (signature.isSignatureTimeStamp) {
        return { label: i18n._(msg`Час підпису (підтверджено кваліфікованою позначкою часу для підпису від Надавача)`), value };
    }

    if (signature.isTimeStamp) {
        return { label: i18n._(msg`Час підпису (підтверджено кваліфікованою позначкою часу для даних від Надавача)`), value };
    }

    if (signature.isClaimed) {
        return {
            label: i18n._(msg`Час підпису (вказаний у документі, не підтверджено кваліфікованою позначкою часу)`),
            value,
            warning: true,
        };
    }

    return {
        label: i18n._(msg`Час підпису (не підтверджено кваліфікованою позначкою часу для підпису від Надавача)`),
        value,
        warning: true,
    };
}

/**
 * The heading of a signature: «Підписувач» or «Електронна печатка», numbered when the file holds several.
 * @param signature The signature.
 * @param index Its place, from 0.
 * @param count How many the file holds.
 * @returns The heading.
 */
export function signerHeading(signature: VerifiedSignature, index: number, count: number): string {
    const title = signature.stamp ? i18n._(msg`Електронна печатка`) : i18n._(msg`Підписувач`);
    return count > 1 ? `${title} - ${index + 1}` : title;
}

/**
 * Every row about one signature, as Дія lists them; rows the signature says nothing of are left out.
 * @param result The verification.
 * @param signature The signature.
 * @param index Its place, from 0.
 * @returns The rows.
 */
export function signatureRows(result: VerifyResult, signature: VerifiedSignature, index: number): SignatureRow[] {
    const signer = signature.signer;
    const rows: (SignatureRow | null)[] = [
        { label: signerHeading(signature, index, result.signatures.length), value: signer.commonName || signer.fullName },
        signer.fullName ? { label: i18n._(msg`ПІБ`), value: signer.fullName } : null,
        row(i18n._(msg`Країна`), countryName(signer.country)),
        row(i18n._(msg`РНОКПП`), signer.drfo),
        row(i18n._(msg`Організація (установа)`), signer.organization),
        row(i18n._(msg`Код ЄДРПОУ`), signer.edrpou),
        row(i18n._(msg`Посада`), signer.title),
        timeRow(signature),
        row(i18n._(msg`Хто видав сертифікат`), signer.issuer),
        row(i18n._(msg`Серійний номер`), signer.serial),
        row(i18n._(msg`Алгоритм підпису`), keyTypeName(signature.keyType)),
        signature.qualified === null || signature.qualified === undefined
            ? null
            : {
                  label: i18n._(msg`Тип підпису`),
                  // A qualified signature needs both a qualified certificate and a key on a qualified device (QSCD).
                  value: signature.qualified && signature.qscd ? i18n._(msg`Кваліфікований`) : i18n._(msg`Удосконалений`),
              },
        { label: i18n._(msg`Тип контейнера`), value: containerName(result) },
        { label: i18n._(msg`Рівень підпису`), value: levelTitle(result, signature.level) },
        signature.qualified === null || signature.qualified === undefined
            ? null
            : {
                  label: i18n._(msg`Сертифікат`),
                  // A certificate is qualified or not; «удосконалений» is said of a signature (Law 2155-VIII).
                  value: signature.qualified ? i18n._(msg`Кваліфікований`) : i18n._(msg`Некваліфікований`),
                  warning: !signature.qualified,
              },
    ];
    return rows.filter((item): item is SignatureRow => item !== null);
}

/** A file of the protocol: its name and size. */
export interface ProtocolFile {
    /** The name. */
    readonly name: string;
    /** The size in bytes. */
    readonly size: number;
}

/** What the protocol of a signature is made of. */
export interface ProtocolInput {
    /** The verification of the signed file. */
    readonly result: VerifyResult;
    /** The file with the signature. */
    readonly signatureFile: ProtocolFile;
    /** The files that were signed (beside a detached signature, or inside the signed file). */
    readonly dataFiles: readonly ProtocolFile[];
    /** When it was made. */
    readonly createdAt: Date;
}

/**
 * The protocol of creating and verifying a signature, as Дія writes it into `<name>_Validation_Report.pdf`: the time,
 * the signed file, the files checked, the result, every signature's rows and a warning for a time no qualified
 * time-stamp confirms. Every line is the verification in the browser by the IIT library.
 * @param input The verification and the files.
 * @returns The text of the document.
 */
export function protocolDocument({ result, signatureFile, dataFiles, createdAt }: ProtocolInput): TextDocument {
    const lines: TextLine[] = [
        { kind: "title", text: i18n._(msg`КОД — кабінет організаційних документів`) },
        { kind: "blank" },
        { kind: "title", text: i18n._(msg`ПРОТОКОЛ`) },
        { kind: "title", text: i18n._(msg`створення та перевірки кваліфікованого та удосконаленого електронного підпису`) },
        { kind: "blank" },
        { kind: "field", label: i18n._(msg`Дата та час`), value: formatDateTime(createdAt.toISOString()) },
        { kind: "blank" },
        { kind: "field", label: i18n._(msg`Назва файлу з підписом`), value: signatureFile.name },
        { kind: "field", label: i18n._(msg`Розмір файлу з підписом`), value: formatFileSize(signatureFile.size) },
        { kind: "blank" },
        { kind: "text", text: i18n._(msg`Перевірені файли:`), bold: true },
    ];
    for (const file of dataFiles) {
        lines.push(
            { kind: "field", label: i18n._(msg`Назва файлу без підпису`), value: file.name },
            { kind: "field", label: i18n._(msg`Розмір файлу без підпису`), value: formatFileSize(file.size) },
        );
    }

    lines.push({ kind: "blank" }, { kind: "field", label: i18n._(msg`Результат перевірки підпису`), value: outcomeOf(result) });
    result.signatures.forEach((signature, index) => {
        lines.push({ kind: "blank" });
        for (const item of signatureRows(result, signature, index)) {
            lines.push({ kind: "field", label: item.label, value: item.value });
        }
    });

    if (result.signatures.some((signature) => !signature.isTimeStamp)) {
        lines.push(
            { kind: "blank" },
            {
                kind: "text",
                text: i18n._(
                    msg`Увага: час підпису не підтверджено кваліфікованою електронною позначкою часу. Для постійного зберігання електронних даних вона обов'язкова (частина четверта статті 26 Закону України «Про електронну ідентифікацію та електронні довірчі послуги»).`,
                ),
            },
        );
    }

    return {
        title: i18n._(msg`Протокол створення та перевірки кваліфікованого та удосконаленого електронного підпису`),
        author: i18n._(msg`КОД`),
        lines,
        footer: i18n._(msg`КОД · перевірено бібліотекою ІІТ у браузері`),
    };
}

/**
 * The file name of a protocol, as Дія names it: the signed file's (or the archive's) name without its extension and
 * `_Validation_Report.pdf`.
 * @param dataName The name of the signed file, or of the signature file when several files were signed.
 * @returns The name.
 */
export function protocolFileName(dataName: string): string {
    const dot = dataName.lastIndexOf(".");
    const base = dot > 0 ? dataName.slice(0, dot) : dataName;
    return `${base || "signature"}_Validation_Report.pdf`;
}

/**
 * The outcome of the verification in one phrase.
 * @param result The verification.
 * @returns The phrase.
 */
function outcomeOf(result: VerifyResult): string {
    if (result.structureUnchecked) {
        return i18n._(msg`Підписи підтверджено бібліотекою, будову PDF не вдалося перевірити`);
    }

    if (result.changedAfterSigning) {
        return i18n._(msg`Підписи дійсні, але файл змінено після останнього підпису`);
    }

    return result.signatures.length > 1 ? i18n._(msg`Підписи дійсні`) : i18n._(msg`Підпис дійсний`);
}

/**
 * A row, or nothing for an empty value.
 * @param label The label.
 * @param value The value.
 * @returns The row or null.
 */
function row(label: string, value: string | null | undefined): SignatureRow | null {
    return value ? { label, value } : null;
}

/**
 * The name of a country by its ISO code in the language of the page («Україна»), the code itself when the browser
 * cannot name it.
 * @param code The code.
 * @returns The name, or null.
 */
function countryName(code: string | null | undefined): string | null {
    if (!code) {
        return null;
    }

    try {
        return new Intl.DisplayNames([formattingLocale()], { type: "region" }).of(code.toUpperCase()) ?? code;
    } catch {
        return code;
    }
}

/**
 * «Не визначено»: what the library did not tell.
 * @returns The text.
 */
function unknown(): string {
    return i18n._(msg`Не визначено`);
}
