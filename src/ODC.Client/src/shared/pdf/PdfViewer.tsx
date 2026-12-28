import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { ChevronDown, ChevronUp, Download, RotateCw, ZoomIn, ZoomOut } from "lucide-react";
import { useEffect, useEffectEvent, useLayoutEffect, useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Progress } from "@/shared/ui/Progress";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { openPdf, PdfError, type PdfDocument, type PdfProblem } from "./pdfDocument";
import { PdfPage } from "./PdfPage";
import styles from "./PdfViewer.module.css";

/**
 * Props of {@link PdfViewer}.
 */
export interface PdfViewerProps {
    /** The name of the file. */
    readonly fileName: string;
    /**
     * Gives the bytes to show. The caller has checked them against the registered SHA-256 (`readCheckedPdf`), so what is
     * read is what is signed. They are left as they are.
     */
    readonly load: (signal: AbortSignal) => Promise<ArrayBuffer>;
    /** The address the same file is downloaded from. */
    readonly downloadUrl: string;
}

/**
 * The file in the viewer: being read, open, refused for a reason that trying again does not change, or not loaded.
 */
type FileState =
    | { readonly kind: "loading" }
    | { readonly kind: "open"; readonly file: PdfDocument }
    | { readonly kind: "refused"; readonly reason: MessageDescriptor }
    | { readonly kind: "failed" };

/**
 * A place in the file: a page and how far down it (0 its top, 1 its bottom).
 */
interface Place {
    readonly page: number;
    readonly part: number;
}

/** What to say about a file that is not shown; `unavailable` is a failed load, with a button to try again. */
const reasons: Readonly<Record<Exclude<PdfProblem, "unavailable">, MessageDescriptor>> = {
    changed: msg`Контрольна сума файлу не збігається із зареєстрованою, тому показати його не можна. Повідомте адміністратора.`,
    password: msg`Файл захищено паролем. Завантажте його й відкрийте у своїй програмі.`,
    broken: msg`Не вдалося прочитати цей PDF: можливо, файл пошкоджено. Завантажте його й спробуйте відкрити у своїй програмі.`,
    long: msg`У файлі понад 2000 сторінок. Завантажте його, щоб прочитати у своїй програмі.`,
};

/** The zoom levels: 1 fits the page into the width of the window. */
const zooms = [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4] as const;

/** CSS pixels per PDF point of a page that has all the room it wants: an A4 sheet is then about 950 pixels wide. */
const comfortable = 1.6;

/**
 * Reads a PDF inside the cabinet: the pages one under another, moving to a page, the zoom. Nothing in the file is active
 * — no scripts, links or form fields; it is drawn as a picture with its text over it.
 * @param props The props.
 * @returns The viewer.
 */
export function PdfViewer({ fileName, load, downloadUrl }: PdfViewerProps) {
    const { t } = useLingui();
    const [attempt, setAttempt] = useState(0);
    const [state, setState] = useState<FileState>({ kind: "loading" });
    const [zoom, setZoom] = useState<number>(1);
    const [current, setCurrent] = useState(1);
    const [announcement, setAnnouncement] = useState("");
    const [room, setRoom] = useState(0);
    const [near, setNear] = useState<ReadonlySet<number>>(new Set());
    /** The pages shown so far of which something is missing. */
    const [incomplete, setIncomplete] = useState<ReadonlySet<number>>(new Set());
    const stage = useRef<HTMLDivElement>(null);
    const place = useRef<Place>({ page: 1, part: 0 });
    /** Where a move to a page or a new size left the scrolling, until the person scrolls on. */
    const settled = useRef<number | null>(null);

    const file = state.kind === "open" ? state.file : null;
    const count = file?.pages.length ?? 0;
    const shown = file !== null && room > 0;

    const readBytes = useEffectEvent((signal: AbortSignal) => load(signal));
    const showFailure = useEffectEvent((error: unknown) => {
        if (error instanceof PdfError && error.problem !== "unavailable") {
            setState({ kind: "refused", reason: reasons[error.problem] });
        } else {
            setState({ kind: "failed" });
            toast(describeError(error, t`Не вдалося відкрити файл. Спробуйте ще раз.`), { tone: "error" });
        }
    });

    useEffect(() => {
        const reading = new AbortController();
        const { signal } = reading;
        readBytes(signal)
            .then((bytes) => openPdf(bytes, signal))
            .then(
                (opened) => signal.aborted || setState({ kind: "open", file: opened }),
                (error: unknown) => signal.aborted || showFailure(error),
            );
        return () => reading.abort();
    }, [attempt]);

    // The width the pages may take follows the window.
    useEffect(() => {
        const element = stage.current;
        if (!element) {
            return;
        }

        // The content box: the room without the padding around the pages.
        const observer = new ResizeObserver(([entry]) => setRoom(entry?.contentRect.width ?? 0));
        observer.observe(element);
        return () => observer.disconnect();
    }, []);

    // Only the pages in the window and a window's height around it are drawn.
    useEffect(() => {
        const element = stage.current;
        if (!shown || !element) {
            return;
        }

        const observer = new IntersectionObserver((entries) => setNear((known) => withSeen(known, entries)), {
            root: element,
            rootMargin: "100% 0px",
        });
        element.querySelectorAll("[data-page]").forEach((page) => observer.observe(page));
        return () => observer.disconnect();
    }, [shown]);

    // A new size keeps the place the person was reading in the middle of the window.
    useLayoutEffect(() => {
        const element = stage.current;
        const page = element && pageElement(element, place.current.page);
        if (!page) {
            return;
        }

        const { page: number, part } = place.current;
        const top = page.offsetTop + part * page.offsetHeight - element.clientHeight / 2;
        element.scrollTop = number === 1 && part === 0 ? 0 : top;
        element.scrollLeft = (element.scrollWidth - element.clientWidth) / 2;
        settled.current = element.scrollTop;
    }, [zoom, room]);

    /**
     * Follows the scrolling: the page in the middle of the window is the current one. The scrolling a move to a page
     * caused changes nothing: the last page of a file may be too short to reach the middle.
     */
    function follow(): void {
        const element = stage.current;
        if (!shown || !element || (settled.current !== null && Math.abs(element.scrollTop - settled.current) < 2)) {
            return;
        }

        settled.current = null;
        place.current = placeIn(element);
        setCurrent(place.current.page);
    }

    /**
     * Moves to a page.
     * @param number The page number; one outside the file means its first or last page.
     */
    function go(number: number): void {
        const target = Math.min(count, Math.max(1, number));
        const element = stage.current;
        const page = element && pageElement(element, target);
        if (!page) {
            return;
        }

        // The page takes the place the first one has at the top: as far from the edge.
        element.scrollTop = page.offsetTop - (pageElement(element, 1)?.offsetTop ?? 0);
        settled.current = element.scrollTop;
        const found = placeIn(element);
        place.current = found.page === target ? found : { page: target, part: 0.5 };
        setCurrent(target);
        setAnnouncement(t`Сторінка ${target} з ${count}`);
    }

    /**
     * Turns one page. At the first and the last one the button goes off, so the keyboard moves to the pages.
     * @param number The page number.
     */
    function turn(number: number): void {
        go(number);
        if (number <= 1 || number >= count) {
            stage.current?.focus();
        }
    }

    /**
     * Takes another zoom level. At the ends of the scale the button goes off, so the keyboard moves to the pages.
     * @param index The position of the level in {@link zooms}.
     */
    function magnify(index: number): void {
        setZoom(zooms[index] ?? 1);
        if (index <= 0 || index >= zooms.length - 1) {
            stage.current?.focus();
        }
    }

    const level = zooms.findIndex((item) => item === zoom);
    return (
        <div className={styles.viewer}>
            <div className={styles.toolbar} role="group" aria-label={t`Перегляд файлу`}>
                <div className={styles.group}>
                    <Button variant="ghost" size="sm" iconOnly icon={ChevronUp} disabled={current <= 1} onClick={() => turn(current - 1)}>
                        {t`Попередня сторінка`}
                    </Button>
                    <PageNumber current={current} count={count} onGo={go} />
                    <Button
                        variant="ghost"
                        size="sm"
                        iconOnly
                        icon={ChevronDown}
                        disabled={current >= count}
                        onClick={() => turn(current + 1)}
                    >
                        {t`Наступна сторінка`}
                    </Button>
                </div>
                <div className={styles.group}>
                    <Button
                        variant="ghost"
                        size="sm"
                        iconOnly
                        icon={ZoomOut}
                        disabled={!file || level <= 0}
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
                        disabled={!file || level >= zooms.length - 1}
                        onClick={() => magnify(level + 1)}
                    >
                        {t`Збільшити`}
                    </Button>
                </div>
                <ButtonLink className={styles.download} href={downloadUrl} download="" variant="secondary" size="sm" icon={Download}>
                    {t`Завантажити`}
                </ButtonLink>
            </div>
            <p className={layout.visuallyHidden} aria-live="polite">
                {announcement}
            </p>
            {file?.doubtful && (
                <Alert tone="danger">
                    {t`Кабінет не зміг перевірити будову цього файлу, тому інші програми можуть показати його інакше. Перед підписанням завантажте файл і прочитайте його в іншій програмі.`}
                </Alert>
            )}
            {file?.scripted && (
                <Alert>{t`У файлі є сценарії. Кабінет їх не виконує, тому в іншій програмі файл може виглядати інакше.`}</Alert>
            )}
            {file?.dynamicForm && (
                <Alert>{t`Файл містить динамічну форму (XFA). Кабінет може показати не весь її вміст: перевірте файл у своїй програмі.`}</Alert>
            )}
            {file?.layered && (
                <Alert>
                    {t`У файлі є вимкнені шари. Кабінет їх не показує, але інша програма може показати або надрукувати їх. Перед підписанням перевірте шари у своїй програмі.`}
                </Alert>
            )}
            {file?.printOnly && (
                <Alert>
                    {t`Частину вмісту файлу видно лише на папері: кабінет її не показує. Перед підписанням завантажте файл і перегляньте його перед друком у своїй програмі.`}
                </Alert>
            )}
            {file?.attached && (
                <Alert>
                    {t`У цей файл вкладено інші файли. Кабінет їх не показує, а підпис охоплює і їх. Щоб прочитати їх, завантажте файл і відкрийте у своїй програмі.`}
                </Alert>
            )}
            {incomplete.size > 0 && (
                <Alert tone="danger">
                    {t`Не вдалося показати весь вміст. Сторінки: ${numberRanges(incomplete)}. Перед підписанням завантажте файл і перевірте їх у своїй програмі.`}
                </Alert>
            )}
            <div
                ref={stage}
                className={styles.stage}
                role="region"
                aria-label={t`Сторінки файлу ${fileName}`}
                aria-busy={state.kind === "loading" || undefined}
                tabIndex={0}
                data-initial-focus=""
                onScroll={follow}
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
                {shown && (
                    <div className={styles.pages}>
                        {file.pages.map((size, index) => (
                            <PdfPage
                                key={index}
                                file={file}
                                number={index + 1}
                                size={size}
                                width={Math.floor(Math.min(room, size.width * comfortable) * zoom)}
                                near={near.has(index + 1)}
                                onIncomplete={(number) =>
                                    setIncomplete((known) => (known.has(number) ? known : new Set(known).add(number)))
                                }
                            />
                        ))}
                    </div>
                )}
            </div>
        </div>
    );
}

/**
 * Finds the element of a page.
 * @param stage The scrolling window.
 * @param number The page number.
 * @returns The element, or null while the pages are not shown.
 */
function pageElement(stage: HTMLElement, number: number): HTMLElement | null {
    return stage.querySelector<HTMLElement>(`[data-page="${number}"]`);
}

/**
 * Finds the place in the middle of the window; at the very top it is the beginning of the file.
 * @param stage The scrolling window with the pages.
 * @returns The place.
 */
function placeIn(stage: HTMLElement): Place {
    const middle = stage.scrollTop + stage.clientHeight / 2;
    const page = [...stage.querySelectorAll<HTMLElement>("[data-page]")].findLast((item) => item.offsetTop <= middle);
    if (!page || stage.scrollTop <= 0) {
        return { page: 1, part: 0 };
    }

    return { page: Number(page.dataset.page), part: Math.min(1, (middle - page.offsetTop) / Math.max(1, page.offsetHeight)) };
}

/**
 * Notes which pages came near the window and which left it.
 * @param known The pages near it so far.
 * @param entries What the browser observed.
 * @returns The pages near it now.
 */
function withSeen(known: ReadonlySet<number>, entries: readonly IntersectionObserverEntry[]): ReadonlySet<number> {
    const next = new Set(known);
    for (const { target, isIntersecting } of entries) {
        const number = Number((target as HTMLElement).dataset.page);
        if (isIntersecting) {
            next.add(number);
        } else {
            next.delete(number);
        }
    }

    return next;
}

/**
 * Writes page numbers shortly: "2, 5–8".
 * @param numbers The numbers.
 * @returns The text.
 */
function numberRanges(numbers: ReadonlySet<number>): string {
    const ranges: [number, number][] = [];
    for (const number of [...numbers].sort((a, b) => a - b)) {
        const last = ranges.at(-1);
        if (last?.[1] === number - 1) {
            last[1] = number;
        } else {
            ranges.push([number, number]);
        }
    }

    return ranges.map(([from, to]) => (from === to ? String(from) : `${from}–${to}`)).join(", ");
}

/**
 * Props of {@link PageNumber}.
 */
interface PageNumberProps {
    /** The current page. */
    readonly current: number;
    /** How many pages the file has; 0 while it is not open. */
    readonly count: number;
    /** Called with the typed number. */
    readonly onGo: (number: number) => void;
}

/**
 * The number of the current page, which takes another number to move there (Enter, or leaving the field).
 * @param props The props.
 * @returns The field.
 */
function PageNumber({ current, count, onGo }: PageNumberProps) {
    const { t } = useLingui();
    /** What is being typed; null shows the current page. */
    const [typed, setTyped] = useState<string | null>(null);

    /**
     * Moves to the typed page; a text that is no number gives the current page back.
     */
    function apply(): void {
        const number = typed === null ? Number.NaN : Number.parseInt(typed, 10);
        setTyped(null);
        if (Number.isFinite(number)) {
            onGo(number);
        }
    }

    return (
        <span className={styles.number}>
            <TextInput
                compact
                className={styles.input}
                inputMode="numeric"
                enterKeyHint="go"
                autoComplete="off"
                aria-label={t`Номер сторінки`}
                disabled={count === 0}
                value={count === 0 ? "" : (typed ?? String(current))}
                onChange={(event) => setTyped(event.target.value)}
                onFocus={(event) => event.target.select()}
                onBlur={apply}
                onKeyDown={(event) => {
                    if (event.key === "Enter") {
                        event.preventDefault();
                        apply();
                    }
                }}
            />
            {count > 0 && <span>{t`з ${count}`}</span>}
        </span>
    );
}
