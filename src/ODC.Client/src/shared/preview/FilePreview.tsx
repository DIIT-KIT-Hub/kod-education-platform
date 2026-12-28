import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { Download, FileText, MoveHorizontal, RotateCw, TriangleAlert, ZoomIn, ZoomOut } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState, type KeyboardEvent } from "react";
import { describeError } from "@/shared/api/problem";
import { useGridState } from "@/shared/lib/gridView";
import { PdfError } from "@/shared/pdf/pdfDocument";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { Progress } from "@/shared/ui/Progress";
import { toast } from "@/shared/ui/Toast";
import {
    imagePixels,
    imageType,
    maxImagePixels,
    readTable,
    readText,
    type PreviewKind,
    type TableContent,
    type TextContent,
} from "./fileContent";
import styles from "./FilePreview.module.css";

/**
 * Props of {@link FilePreview}.
 */
export interface FilePreviewProps {
    /** How the file is shown. */
    readonly kind: Exclude<PreviewKind, "pdf">;
    /** The name of the file. */
    readonly fileName: string;
    /** Gives the checked bytes; they are left as they are. */
    readonly load: (signal: AbortSignal) => Promise<ArrayBuffer>;
    /** The address the same file is downloaded from. */
    readonly downloadUrl: string;
}

/**
 * The file in the window: being read, an image at an address of its own, a text (with its table when it is one), refused
 * for a reason that trying again does not change, or not loaded.
 */
type FileState =
    | { readonly kind: "loading" }
    | { readonly kind: "image"; readonly url: string }
    | { readonly kind: "text"; readonly content: TextContent; readonly table: TableContent | null }
    | { readonly kind: "refused"; readonly reason: MessageDescriptor }
    | { readonly kind: "failed" };

/** What to say about a file with other bytes than the registered ones. */
const changed = msg`Контрольна сума файлу не збігається із зареєстрованою, тому показати його не можна. Повідомте адміністратора.`;

/** What to say about an image the browser cannot draw. */
const broken = msg`Не вдалося показати зображення: можливо, файл пошкоджено. Завантажте його й спробуйте відкрити у своїй програмі.`;

/** What to say about an image of more pixels than a page should decode. */
const huge = msg`Зображення завелике, щоб показати його тут. Завантажте його й відкрийте у своїй програмі.`;

/** The zoom levels of an image: 1 fits it into the width of the window. */
const zooms = [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4] as const;

/** The position of the level that fits the width. */
const fitted = zooms.indexOf(1);

/**
 * Shows an image or a text of a document. The content is never read as HTML: an image is a picture of a `blob:` address
 * made of the checked bytes, a text is text.
 * @param props The props.
 * @returns The viewer.
 */
export function FilePreview({ kind, fileName, load, downloadUrl }: FilePreviewProps) {
    const { t } = useLingui();
    const [attempt, setAttempt] = useState(0);
    const [state, setState] = useState<FileState>({ kind: "loading" });
    const [level, setLevel] = useState<number>(fitted);
    /** The width of the image in its own pixels; 0 until it is drawn. */
    const [width, setWidth] = useState(0);
    const [raw, setRaw] = useState(false);
    const stage = useRef<HTMLDivElement>(null);

    const zoom = zooms[level] ?? 1;
    const table = state.kind === "text" && !raw ? state.table : null;
    const cut = state.kind === "text" && (table ?? state.content).cut;

    const readBytes = useEffectEvent((signal: AbortSignal) => load(signal));
    const show = useEffectEvent((bytes: ArrayBuffer): string | null => {
        if (kind === "image") {
            // A small file may declare a picture of gigabytes: it is not handed to the browser's decoder (security test S10-03).
            if ((imagePixels(bytes) ?? 0) > maxImagePixels) {
                setState({ kind: "refused", reason: huge });
                return null;
            }

            const url = URL.createObjectURL(new Blob([bytes], { type: imageType(fileName) }));
            setState({ kind: "image", url });
            return url;
        }

        const content = readText(bytes);
        setState({ kind: "text", content, table: kind === "csv" ? tableOf(content) : null });
        return null;
    });
    const showFailure = useEffectEvent((error: unknown) => {
        if (error instanceof PdfError && error.problem === "changed") {
            setState({ kind: "refused", reason: changed });
        } else {
            setState({ kind: "failed" });
            toast(describeError(error, t`Не вдалося відкрити файл. Спробуйте ще раз.`), { tone: "error" });
        }
    });

    useEffect(() => {
        const reading = new AbortController();
        const { signal } = reading;
        let url: string | null = null;
        readBytes(signal)
            .then((bytes) => {
                if (!signal.aborted) {
                    url = show(bytes);
                }
            })
            .catch((error: unknown) => {
                if (!signal.aborted) {
                    showFailure(error);
                }
            });
        return () => {
            reading.abort();
            if (url !== null) {
                URL.revokeObjectURL(url);
            }
        };
    }, [attempt]);

    /**
     * Takes another zoom level. At the ends of the scale the button goes off, so the keyboard moves to the image.
     * @param next The position of the level in {@link zooms}; one outside the scale changes nothing.
     */
    function magnify(next: number): void {
        if (width === 0 || next < 0 || next >= zooms.length) {
            return;
        }

        setLevel(next);
        if (next === 0 || next === zooms.length - 1) {
            stage.current?.focus();
        }
    }

    /**
     * Zooms an image with the keyboard: plus, minus and zero. The browser's own zoom (with Ctrl or ⌘) stays its own.
     * @param event The key.
     */
    function press(event: KeyboardEvent): void {
        if (state.kind !== "image" || event.ctrlKey || event.metaKey || event.altKey) {
            return;
        }

        // "=" is the plus key without Shift.
        if (event.key === "+" || event.key === "=") {
            magnify(level + 1);
        } else if (event.key === "-") {
            magnify(level - 1);
        } else if (event.key === "0") {
            magnify(fitted);
        } else {
            return;
        }

        event.preventDefault();
    }

    return (
        <div className={styles.viewer}>
            <div className={styles.toolbar} role="group" aria-label={t`Перегляд файлу`}>
                {kind === "image" && (
                    <div className={styles.group}>
                        <Button
                            variant="ghost"
                            size="sm"
                            iconOnly
                            icon={ZoomOut}
                            disabled={width === 0 || level <= 0}
                            onClick={() => magnify(level - 1)}
                        >
                            {t`Зменшити`}
                        </Button>
                        <span className={styles.zoom} role="status">
                            {Math.round(zoom * 100)}%
                        </span>
                        <Button
                            variant="ghost"
                            size="sm"
                            iconOnly
                            icon={ZoomIn}
                            disabled={width === 0 || level >= zooms.length - 1}
                            onClick={() => magnify(level + 1)}
                        >
                            {t`Збільшити`}
                        </Button>
                        <Button
                            variant="ghost"
                            size="sm"
                            iconOnly
                            icon={MoveHorizontal}
                            disabled={width === 0 || level === fitted}
                            onClick={() => {
                                magnify(fitted);
                                // The button goes off with the click.
                                stage.current?.focus();
                            }}
                        >
                            {t`За шириною вікна`}
                        </Button>
                    </div>
                )}
                {state.kind === "text" && state.table && (
                    <Button variant="ghost" size="sm" onClick={() => setRaw(!raw)}>
                        {raw ? t`Показати таблицею` : t`Показати як текст`}
                    </Button>
                )}
                <ButtonLink className={styles.download} href={downloadUrl} download="" variant="secondary" size="sm" icon={Download}>
                    {t`Завантажити`}
                </ButtonLink>
            </div>
            {cut && (
                <Alert tone="outline" icon={TriangleAlert}>
                    {t`Показано лише початок файлу. Щоб прочитати його повністю, завантажте файл.`}
                </Alert>
            )}
            {/* The region scrolls with the arrow keys and zooms an image with plus, minus and zero (press). */}
            {/* eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions -- see above */}
            <div
                ref={stage}
                className={styles.stage}
                role="region"
                aria-label={t`Вміст файлу ${fileName}`}
                aria-busy={state.kind === "loading" || undefined}
                tabIndex={0}
                data-initial-focus=""
                onKeyDown={press}
            >
                {state.kind === "loading" && <Progress />}
                {state.kind === "refused" && <Alert tone="danger">{t(state.reason)}</Alert>}
                {state.kind === "failed" && (
                    <Button
                        variant="secondary"
                        icon={RotateCw}
                        onClick={() => {
                            setState({ kind: "loading" });
                            setAttempt(attempt + 1);
                            // The button goes away with the click: the keyboard stays in the viewer.
                            stage.current?.focus();
                        }}
                    >
                        {t`Спробувати ще раз`}
                    </Button>
                )}
                {state.kind === "image" && (
                    <img
                        className={styles.image}
                        src={state.url}
                        alt={fileName}
                        style={width > 0 ? { width: `calc(min(100%, ${width}px) * ${zoom})` } : { maxWidth: "100%" }}
                        onLoad={(event) => setWidth(event.currentTarget.naturalWidth)}
                        onError={() => setState({ kind: "refused", reason: broken })}
                    />
                )}
                {table && <Table rows={table.rows} caption={fileName} />}
                {state.kind === "text" && !table && <pre className={styles.text}>{state.content.text}</pre>}
            </div>
        </div>
    );
}

/**
 * A row of a CSV file.
 */
interface CsvRow {
    /** Its number in the file, which names it: rows may be alike. */
    readonly number: number;
    /** Its cells. */
    readonly cells: readonly string[];
}

/**
 * Reads a CSV file as a table; one with nothing under its headings stays a text.
 * @param content The text.
 * @returns The table, or null.
 */
function tableOf(content: TextContent): TableContent | null {
    const table = readTable(content);
    return table.rows.length > 1 ? table : null;
}

/**
 * Props of {@link Table}.
 */
interface TableProps {
    /** The rows, the first one with the headings. */
    readonly rows: TableContent["rows"];
    /** What the table is, for a screen reader. */
    readonly caption: string;
}

/**
 * The rows of a CSV file, ten at a time: in the order of the file until a column is chosen to sort by.
 * @param props The props.
 * @returns The table.
 */
function Table({ rows, caption }: TableProps) {
    const { t } = useLingui();
    const grid = useGridState();
    const [head = [], ...body] = rows;
    const columns: ListColumn<CsvRow>[] = head.map((title, index) => ({
        key: String(index),
        title: title.trim() || `${t`Стовпець`} ${index + 1}`,
        sortValue: (row) => row.cells[index],
        render: (row) => row.cells[index],
    }));

    return (
        <DataGrid
            columns={columns}
            rows={body.map((cells, number): CsvRow => ({ number, cells }))}
            rowKey={(row) => String(row.number)}
            caption={caption}
            emptyIcon={FileText}
            emptyTitle={caption}
            state={grid}
        />
    );
}
