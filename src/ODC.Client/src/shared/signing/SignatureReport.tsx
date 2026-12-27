import { useLingui } from "@lingui/react/macro";
import { Download, FileText, Stamp, TriangleAlert } from "lucide-react";
import { useId, useState, type ReactNode } from "react";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import { matchesWords, pageOf } from "@/shared/lib/pagedList";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { toast } from "@/shared/ui/Toast";
import type { VerifiedSignature, VerifyResult } from "./client";
import { protocolDocument, protocolFileName, signatureRows, type ProtocolInput, type SignatureRow } from "./signatureRows";
import ink from "@/shared/styles/ink.module.css";
import unfold from "@/shared/styles/unfold.module.css";
import styles from "./SignatureReport.module.css";

/** How many signatures the sheet shows at once. */
const pageSize = 10;

/** The scalloped edge of a seal: a circle whose radius waves fourteen times around, in a box of 48. */
const sealEdge = `M${Array.from({ length: 140 }, (_, step) => {
    const angle = (step / 140) * 2 * Math.PI;
    const radius = 21.5 + 1.5 * Math.cos(14 * angle);
    return `${(24 + radius * Math.sin(angle)).toFixed(2)} ${(24 - radius * Math.cos(angle)).toFixed(2)}`;
}).join("L")}Z`;

/**
 * Props of {@link SignatureReport}.
 */
export interface SignatureReportProps {
    /** The verification of the signed file and the files it covers. */
    readonly input: ProtocolInput;
    /** The serial number of the certificate the person has just signed with: their signature is marked and in sight. */
    readonly ownSerial?: string;
    /** The level of its heading: the one after the heading it stands under. */
    readonly headingLevel?: 2 | 3 | 4;
}

/** A signature of the sheet with what its row shows. */
interface SheetEntry {
    /** Its place in the file, from 0. */
    readonly index: number;
    /** The signature. */
    readonly signature: VerifiedSignature;
    /** The name it is shown by. */
    readonly name: string;
    /** What its unfolded row tells. */
    readonly facts: readonly SignatureRow[];
    /** Whether something about it warns. */
    readonly warns: boolean;
}

/**
 * The name a signature is shown by: the person's full name, else the certificate's common name.
 * @param signature The signature.
 * @returns The name.
 */
function nameOf(signature: VerifiedSignature): string {
    return signature.signer.fullName || signature.signer.commonName;
}

/**
 * The initials of a name, for the badge of a signer: the first letters of its first two words.
 * @param name The name.
 * @returns One or two capital letters.
 */
function initialsOf(name: string): string {
    return name
        .split(/\s+/u)
        .filter(Boolean)
        .slice(0, 2)
        .map((word) => word.charAt(0).toLocaleUpperCase())
        .join("");
}

/**
 * What a row of the sheet tells when it unfolds: every row about the signature but the first one, when it only repeats
 * the person's name (a seal keeps it: it says that it is a seal).
 * @param result The verification.
 * @param signature The signature.
 * @param index Its place, from 0.
 * @returns The facts.
 */
function factsOf(result: VerifyResult, signature: VerifiedSignature, index: number): readonly SignatureRow[] {
    const rows = signatureRows(result, signature, index);
    return !signature.stamp && signature.signer.fullName && rows[0]?.value === signature.signer.fullName ? rows.slice(1) : rows;
}

/**
 * What the verification of a signed file tells: the sheet of its signatures, as a printed document carries one, and the
 * protocol of the check as its tear-off stub (`<name>_Validation_Report.pdf`, made in the browser).
 *
 * Every signature is a row with a seal, the name, the time and a mark when something about it warns; the row unfolds in
 * place into everything the certificate and the signature tell, so there is one list to read and nothing to leaf through.
 * A file may hold hundreds of signatures: the sheet shows ten at a time, and one of several pages can be searched by name
 * and narrowed to the signatures with a warning, which would otherwise be out of sight. Right after signing the sheet
 * opens where the person's own signature stands. A single signature is shown whole at once.
 * @param props The props.
 * @returns The report.
 */
export function SignatureReport({ input, ownSerial, headingLevel = 4 }: SignatureReportProps) {
    const { t } = useLingui();
    const Heading = `h${headingLevel}` as const;
    const titleId = useId();
    const { result } = input;
    const count = result.signatures.length;
    // Whoever signed the file twice has just made the later signature.
    const own = ownSerial ? result.signatures.findLastIndex((signature) => signature.signer.serial === ownSerial) : -1;
    const [busy, setBusy] = useState(false);
    const [page, setPage] = useState(() => Math.floor(Math.max(own, 0) / pageSize) + 1);
    const [term, setTerm] = useState("");
    const [warnedOnly, setWarnedOnly] = useState(false);
    const dataName = input.dataFiles.length === 1 ? (input.dataFiles[0]?.name ?? input.signatureFile.name) : input.signatureFile.name;
    const fileName = protocolFileName(dataName);
    const entries = result.signatures.map((signature, index): SheetEntry => {
        const facts = factsOf(result, signature, index);
        return { index, signature, name: nameOf(signature), facts, warns: facts.some((row) => row.warning) };
    });
    const warned = entries.filter((entry) => entry.warns).length;
    const found = entries.filter(
        (entry) => (!warnedOnly || entry.warns) && matchesWords(`${entry.name} ${entry.signature.signer.organization ?? ""}`, term),
    );
    const listed = pageOf(found, page, pageSize);

    /**
     * Writes the protocol and offers it for download.
     */
    async function download(): Promise<void> {
        setBusy(true);
        try {
            // The writer and its fonts load only when a protocol is asked for.
            const { buildTextPdf } = await import("./pdfWriter");
            const pdf = await buildTextPdf(protocolDocument(input));
            saveBlob(new Blob([pdf], { type: "application/pdf" }), fileName);
        } catch {
            toast(t`Не вдалося створити протокол. Спробуйте ще раз.`, { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    /**
     * Narrows the sheet and shows the first page of what is left.
     * @param next The search.
     * @param onlyWarned Whether to leave only the signatures with a warning.
     */
    function narrow(next: string, onlyWarned: boolean): void {
        setTerm(next);
        setWarnedOnly(onlyWarned);
        setPage(1);
    }

    return (
        <section className={styles.sheet} aria-labelledby={titleId}>
            <header className={styles.head}>
                <Heading id={titleId} className={styles.title}>
                    {count === 1 ? t`Підпис у файлі` : t`Підписи у файлі: ${count}`}
                </Heading>
                {count > pageSize && (
                    <div className={styles.tools}>
                        <SearchInput value={term} placeholder={t`Прізвище або організація`} onSearch={(next) => narrow(next, warnedOnly)} />
                        {warned > 0 && warned < count && (
                            <Button variant="secondary" icon={TriangleAlert} pressed={warnedOnly} onClick={() => narrow(term, !warnedOnly)}>
                                {t`Із зауваженнями: ${warned}`}
                            </Button>
                        )}
                    </div>
                )}
            </header>
            {found.length === 0 && (
                <p className={styles.nobody} role="status">
                    {t`Нікого не знайдено`}
                </p>
            )}
            <ol className={styles.rows}>
                {listed.items.map((entry) => (
                    <li key={entry.index} className={styles.row} data-own={entry.index === own || undefined}>
                        {count === 1 ? (
                            <>
                                <div className={styles.line}>
                                    <SignatureLine entry={entry} own={entry.index === own} />
                                </div>
                                <Facts rows={entry.facts} />
                            </>
                        ) : (
                            <details className={`${unfold.unfold} ${styles.fold}`}>
                                <summary className={styles.line}>
                                    <span className={styles.number}>{entry.index + 1}</span>
                                    <SignatureLine entry={entry} own={entry.index === own} />
                                    <span className={styles.knob} aria-hidden="true" />
                                </summary>
                                <div>
                                    <Facts rows={entry.facts} />
                                </div>
                            </details>
                        )}
                    </li>
                ))}
            </ol>
            {found.length > pageSize && (
                <div className={styles.pages}>
                    <Pager page={listed.page} pageSize={pageSize} totalCount={listed.totalCount} onPage={setPage} />
                </div>
            )}
            <button
                type="button"
                className={`${ink.ink} ${styles.protocol}`}
                aria-label={t`Завантажити протокол ${fileName}`}
                aria-busy={busy}
                // Not disabled: the keyboard stays on it.
                aria-disabled={busy || undefined}
                onClick={() => {
                    if (!busy) {
                        void download();
                    }
                }}
            >
                <FileText aria-hidden className={styles.protocolIcon} />
                <span className={styles.protocolText}>
                    <span className={styles.protocolTitle}>
                        {t`Протокол створення та перевірки кваліфікованого та удосконаленого електронного підпису від ${formatDate(input.createdAt.toISOString())}`}
                    </span>
                    <span className={styles.protocolFile}>{fileName}</span>
                </span>
                <Download aria-hidden className={styles.protocolIcon} />
            </button>
        </section>
    );
}

/**
 * What a row of the sheet shows folded: the seal, whose signature it is, when it was made and whether something warns.
 * @param props The props.
 * @param props.entry The signature.
 * @param props.own Whether the person has just made it.
 * @returns The parts of the row.
 */
function SignatureLine({ entry, own }: { readonly entry: SheetEntry; readonly own: boolean }): ReactNode {
    const { t } = useLingui();
    const { signature, name, warns } = entry;
    return (
        <>
            <span className={styles.seal} data-warning={warns || undefined} aria-hidden="true">
                <svg viewBox="0 0 48 48" focusable="false">
                    <path d={sealEdge} />
                </svg>
                {signature.stamp ? <Icon icon={Stamp} size="sm" /> : <span>{initialsOf(name)}</span>}
            </span>
            <span className={styles.who}>
                <span className={styles.name}>
                    {name} {own && <Badge tone="inverse">{t`Ваш підпис`}</Badge>}
                </span>
                {signature.signer.organization && signature.signer.organization !== name && (
                    <span className={styles.organization}>{signature.signer.organization}</span>
                )}
            </span>
            <span className={styles.time}>
                {signature.time ? <time dateTime={signature.time}>{formatDateTime(signature.time)}</time> : t`Час не вказано`}
            </span>
            {warns && (
                <span className={styles.mark}>
                    <Icon icon={TriangleAlert} size="sm" />
                    <span className={styles.markText}>{t`Є зауваження`}</span>
                </span>
            )}
        </>
    );
}

/**
 * Everything about one signature, each fact under its name, in as many columns as fit.
 * @param props The props.
 * @param props.rows The facts.
 * @returns The list.
 */
function Facts({ rows }: { readonly rows: readonly SignatureRow[] }) {
    return (
        <dl className={styles.facts}>
            {rows.map((row) => (
                <div key={row.label}>
                    <dt>{row.label}</dt>
                    <dd className={row.warning ? styles.warning : undefined}>
                        {row.warning && <Icon icon={TriangleAlert} size="sm" />}
                        <span>{row.value}</span>
                    </dd>
                </div>
            ))}
        </dl>
    );
}
