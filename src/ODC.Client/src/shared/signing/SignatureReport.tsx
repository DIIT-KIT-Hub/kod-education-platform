import { useLingui } from "@lingui/react/macro";
import { ChevronLeft, ChevronRight, Download, FileText, Stamp, TriangleAlert } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import { matchesWords, pageOf } from "@/shared/lib/pagedList";
import { Button } from "@/shared/ui/Button";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { toast } from "@/shared/ui/Toast";
import type { VerifiedSignature } from "./client";
import { protocolDocument, protocolFileName, signatureRows, signerHeading, type ProtocolInput } from "./signatureRows";
import styles from "./SignatureReport.module.css";

/** How many signers the line shows at once, and up to how many signatures the slider marks each with a dot. */
const pageSize = 10;

/**
 * Props of {@link SignatureReport}.
 */
export interface SignatureReportProps {
    /** The verification of the signed file and the files it covers. */
    readonly input: ProtocolInput;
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
 * The width of one place of the slider. It is measured over all of them: a width rounded to whole pixels, taken hundreds
 * of times, would miss the card.
 * @param track The scrolling track.
 * @returns The width in pixels.
 */
function stepOf(track: HTMLElement): number {
    return track.scrollWidth / Math.max(track.childElementCount, 1);
}

/**
 * What the verification of a signed file tells, as Дія shows it after signing and checking: every signer with the
 * time and what confirms it, the certificate, the algorithm, the type of signature and container and the level; and
 * «Протокол створення та перевірки…» as a PDF made in the browser (`<name>_Validation_Report.pdf`).
 *
 * A file may hold hundreds of signatures, so the report does not grow with them: the signers stand in a numbered line of
 * ten to a page (name, time, a mark when something about the signature warns), and the whole of each signature is a card
 * of a slider beside it — a click on a signer, the arrows or a swipe brings its card, and the line turns to its page. A
 * line of several pages can be searched by name and narrowed to the signatures with a warning, which would otherwise be
 * out of sight. Only the current card and its neighbours are drawn. One signature shows only its card.
 * @param props The props.
 * @returns The report.
 */
export function SignatureReport({ input }: SignatureReportProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    const [current, setCurrent] = useState(0);
    const [page, setPage] = useState(1);
    const [term, setTerm] = useState("");
    const [warnedOnly, setWarnedOnly] = useState(false);
    const track = useRef<HTMLDivElement>(null);
    const trackWidth = useRef(0);
    const line = useRef<HTMLOListElement>(null);
    const { result } = input;
    const count = result.signatures.length;
    const dataName = input.dataFiles.length === 1 ? (input.dataFiles[0]?.name ?? input.signatureFile.name) : input.signatureFile.name;
    const fileName = protocolFileName(dataName);
    const shown = Math.min(current, Math.max(count - 1, 0));
    const entries = result.signatures.map((signature, index) => ({
        index,
        signature,
        name: nameOf(signature),
        warns: signatureRows(result, signature, index).some((row) => row.warning),
    }));
    const warned = entries.filter((entry) => entry.warns).length;
    const found = entries.filter((entry) => (!warnedOnly || entry.warns) && matchesWords(entry.name, term));
    const listed = pageOf(found, page, pageSize);

    // The line scrolls on its own on a narrow screen: the current signer stays in sight there, the page never moves.
    useEffect(() => {
        const list = line.current;
        const row = list?.querySelector("[aria-current]")?.parentElement;
        if (list && row) {
            if (row.offsetTop < list.scrollTop) {
                list.scrollTop = row.offsetTop;
            } else if (row.offsetTop + row.offsetHeight > list.scrollTop + list.clientHeight) {
                list.scrollTop = row.offsetTop + row.offsetHeight - list.clientHeight;
            }
        }
    }, [shown]);

    // Another width (a turned phone, a folded menu) moves every place: the current card stays the one in view.
    useEffect(() => {
        const element = track.current;
        if (!element) {
            return undefined;
        }

        const observer = new ResizeObserver(() => {
            const width = element.getBoundingClientRect().width;
            if (trackWidth.current > 0 && width !== trackWidth.current) {
                element.style.scrollBehavior = "auto";
                element.scrollLeft = shown * stepOf(element);
            }

            trackWidth.current = width;
        });
        observer.observe(element);
        return () => observer.disconnect();
    }, [shown]);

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
            toast(t`Не вдалося створити протокол.`, { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    /**
     * Brings the card of a signature into the slider: smoothly to a neighbour (unless the person asked for less motion: the
     * track's CSS), at once to a farther one, since the cards between are not drawn — also when quick clicks run ahead of
     * the movement.
     * @param index The signature's place, from 0.
     */
    function show(index: number): void {
        const next = Math.min(Math.max(index, 0), count - 1);
        choose(next);
        const element = track.current;
        if (element) {
            const target = next * stepOf(element);
            element.style.scrollBehavior = Math.abs(target - element.scrollLeft) > 1.5 * stepOf(element) ? "auto" : "";
            element.scrollLeft = target;
        }
    }

    /**
     * Makes a signature the current one and turns the line to its page; a signer the search or the filter leaves out ends
     * them, so the current one is always in the line.
     * @param index The signature's place, from 0.
     */
    function choose(index: number): void {
        setCurrent(index);
        const place = found.findIndex((entry) => entry.index === index);
        if (place < 0) {
            setTerm("");
            setWarnedOnly(false);
        }

        setPage(Math.floor((place < 0 ? index : place) / pageSize) + 1);
    }

    /**
     * Narrows the line and shows the first page of what is left.
     * @param next The search.
     * @param onlyWarned Whether to leave only the signatures with a warning.
     */
    function narrow(next: string, onlyWarned: boolean): void {
        setTerm(next);
        setWarnedOnly(onlyWarned);
        setPage(1);
    }

    /**
     * Follows a swipe of the slider once it came to rest (a smooth scroll passes the cards between, which must not flicker
     * through the line): the card that fills it is the current one.
     */
    function followScroll(): void {
        const element = track.current;
        if (element && element.scrollWidth > 0) {
            const index = Math.round(element.scrollLeft / stepOf(element));
            if (index !== shown && index >= 0 && index < count) {
                choose(index);
            }
        }
    }

    const cards = (
        <div ref={track} className={styles.track} onScrollEnd={followScroll}>
            {entries.map(({ index, signature, name, warns }) => {
                // The places stay as they are and only what they hold changes: the slider snaps to a place, and one replaced
                // while it moves would send it somewhere else.
                if (Math.abs(index - shown) > 1) {
                    return <div key={index} className={styles.slot} />;
                }

                const rows = signatureRows(result, signature, index);
                return (
                    <div key={index} className={styles.slot}>
                        <section
                            className={styles.card}
                            aria-label={name}
                            aria-roledescription={t`картка підпису`}
                            inert={count > 1 && index !== shown}
                        >
                            <header className={styles.cardHead}>
                                <span className={styles.badge} data-warning={warns || undefined} aria-hidden="true">
                                    {signature.stamp ? <Icon icon={Stamp} /> : initialsOf(name)}
                                </span>
                                <span className={styles.cardTitle}>
                                    <strong>{name}</strong>
                                    <span className={styles.cardMeta}>
                                        {signerHeading(signature, index, count)}
                                        {signature.time && (
                                            <>
                                                {" · "}
                                                <time dateTime={signature.time}>{formatDateTime(signature.time)}</time>
                                            </>
                                        )}
                                    </span>
                                </span>
                                {warns && (
                                    <span className={styles.cardWarning}>
                                        <Icon icon={TriangleAlert} size="sm" />
                                        {t`Є зауваження`}
                                    </span>
                                )}
                            </header>
                            <DescriptionList
                                items={rows.map((row) => [
                                    row.label,
                                    row.warning ? <span className={styles.warning}>{row.value}</span> : row.value,
                                ])}
                            />
                        </section>
                    </div>
                );
            })}
        </div>
    );

    return (
        <div className={styles.report}>
            {count > 1 ? (
                <div className={styles.split}>
                    <div className={styles.signers}>
                        <p className={styles.signersTitle}>{t`Підписи у файлі: ${count}`}</p>
                        {count > pageSize && (
                            <>
                                <SearchInput
                                    value={term}
                                    placeholder={t`Прізвище або ім'я`}
                                    onSearch={(next) => narrow(next, warnedOnly)}
                                />
                                {warned > 0 && warned < count && (
                                    <Button
                                        variant={warnedOnly ? "primary" : "secondary"}
                                        size="sm"
                                        icon={TriangleAlert}
                                        aria-pressed={warnedOnly}
                                        onClick={() => narrow(term, !warnedOnly)}
                                    >
                                        {t`Із зауваженнями: ${warned}`}
                                    </Button>
                                )}
                            </>
                        )}
                        {found.length === 0 && (
                            <p className={styles.nobody} role="status">
                                {t`Нікого не знайдено`}
                            </p>
                        )}
                        <ol ref={line} className={styles.timeline}>
                            {listed.items.map(({ index, signature, name, warns }) => {
                                return (
                                    <li key={index}>
                                        <button
                                            type="button"
                                            className={styles.signer}
                                            aria-current={index === shown || undefined}
                                            onClick={() => show(index)}
                                        >
                                            <span className={styles.node} data-warning={warns || undefined} aria-hidden="true">
                                                {index + 1}
                                            </span>
                                            <span className={styles.signerText}>
                                                <span className={styles.signerName} title={name}>
                                                    {name}
                                                </span>
                                                <span className={styles.signerTime}>
                                                    {signature.time ? (
                                                        <time dateTime={signature.time}>{formatDateTime(signature.time)}</time>
                                                    ) : (
                                                        t`Час не вказано`
                                                    )}
                                                </span>
                                            </span>
                                            {warns && (
                                                <Icon
                                                    icon={TriangleAlert}
                                                    size="sm"
                                                    className={styles.signerWarning}
                                                    label={t`Є зауваження`}
                                                />
                                            )}
                                        </button>
                                    </li>
                                );
                            })}
                        </ol>
                        <Pager page={listed.page} pageSize={pageSize} totalCount={listed.totalCount} onPage={setPage} />
                    </div>
                    <div className={styles.slider} role="group" aria-roledescription={t`карусель`} aria-label={t`Відомості про підписи`}>
                        <div className={styles.sliderBar}>
                            <button
                                type="button"
                                className={styles.arrow}
                                aria-label={t`Попередній підпис`}
                                disabled={shown === 0}
                                onClick={() => show(shown - 1)}
                            >
                                <Icon icon={ChevronLeft} />
                            </button>
                            <span className={styles.counter} aria-live="polite">
                                {t`${shown + 1} з ${count}`}
                            </span>
                            <span className={styles.dots} aria-hidden="true">
                                {count <= pageSize &&
                                    entries.map(({ index }) => (
                                        <span key={index} className={styles.dot} data-current={index === shown || undefined} />
                                    ))}
                            </span>
                            <button
                                type="button"
                                className={styles.arrow}
                                aria-label={t`Наступний підпис`}
                                disabled={shown === count - 1}
                                onClick={() => show(shown + 1)}
                            >
                                <Icon icon={ChevronRight} />
                            </button>
                        </div>
                        {cards}
                    </div>
                </div>
            ) : (
                cards
            )}
            <button
                type="button"
                className={styles.protocol}
                aria-label={t`Завантажити протокол ${fileName}`}
                aria-busy={busy}
                disabled={busy}
                onClick={() => void download()}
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
        </div>
    );
}
