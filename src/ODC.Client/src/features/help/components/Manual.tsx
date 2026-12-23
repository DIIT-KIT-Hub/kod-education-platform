import { useLingui } from "@lingui/react/macro";
import { Info, Lightbulb, Lock, TriangleAlert, X, ZoomIn, type LucideIcon } from "lucide-react";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { Link } from "react-router";
import { Badge } from "@/shared/ui/Badge";
import { Disclosure } from "@/shared/ui/Disclosure";
import { Icon } from "@/shared/ui/Icon";
import layout from "@/shared/styles/layout.module.css";
import { findChapter, findEntry, topicPath } from "@/features/help/lib/contents";
import { screenshotOf } from "@/features/help/lib/images";
import styles from "./Manual.module.css";
import { useManual } from "@/features/help/hooks/manualContext";

/**
 * Props of the content building blocks.
 */
interface ContentProps {
    /** The content. */
    readonly children?: ReactNode;
}

/**
 * Props of the access badge.
 */
interface AccessProps {
    /** Permissions of which one is needed; empty for everyone. */
    readonly permissions: readonly string[];
}

/**
 * Names the permission a page's feature needs when the reader lacks it. A page open to the reader says nothing: a badge on
 * every page would soon stop being read.
 * @param props The permissions.
 * @returns The badge, or nothing when the reader may use the feature.
 */
export function Access({ permissions }: AccessProps) {
    const { t } = useLingui();
    const { permissionTitles, has } = useManual();

    if (permissions.length === 0 || permissions.some(has)) {
        return null;
    }

    const names = permissions.map((code) => permissionTitles.get(code) ?? code);
    const quoted = names.map((name) => t`«${name}»`);
    const required =
        quoted.length === 1
            ? quoted[0]
            : quoted.length === 2
              ? t`${quoted[0]} або ${quoted[1]}`
              : t`${quoted[0]}, ${quoted[1]} або один з інших (${quoted.length - 2})`;
    return (
        <span title={names.join(", ")}>
            <Badge tone="outline" icon={Lock} className={styles.badge}>
                {t`Потрібен дозвіл: ${required}`}
            </Badge>
        </span>
    );
}

/**
 * An interface label (button, field, menu item) written exactly as it appears on screen.
 * @param props The label.
 * @returns The label.
 */
export function Ui({ children }: ContentProps) {
    return <span className={styles.ui}>{children}</span>;
}

/**
 * A key or a key combination (Ctrl + K).
 * @param props The key.
 * @returns The key.
 */
export function Kbd({ children }: ContentProps) {
    return <kbd className={styles.kbd}>{children}</kbd>;
}

/**
 * A value the reader types or sees literally (an address, a file name).
 * @param props The value.
 * @returns The value.
 */
export function Code({ children }: ContentProps) {
    return <code className={styles.code}>{children}</code>;
}

/**
 * Props of a link to another page of the manual.
 */
interface RefProps extends ContentProps {
    /** The topic or the chapter. */
    readonly to: string;
}

/**
 * A link to another page of the manual. Without a text of its own it reads as the title of that page.
 * @param props The topic and the link text.
 * @returns The link.
 */
export function Ref({ to, children }: RefProps) {
    const { t } = useLingui();
    const title = findEntry(to)?.topic.title ?? findChapter(to)?.title;
    return <Link to={topicPath(to)}>{children ?? (title ? t(title) : to)}</Link>;
}

/**
 * Props of {@link Related}.
 */
interface RelatedProps {
    /** The topics, the most useful first. */
    readonly topics: readonly string[];
}

/**
 * The pages to go on with, at the end of a page: their titles as links.
 * @param props The topics.
 * @returns The list.
 */
export function Related({ topics }: RelatedProps) {
    const { t } = useLingui();
    const title = useId();
    return (
        <nav className={styles.related} aria-labelledby={title}>
            <p id={title} className={styles.relatedTitle}>
                {t`Дивіться також`}
            </p>
            <ul>
                {topics.map((topic) => (
                    <li key={topic}>
                        <Ref to={topic} />
                    </li>
                ))}
            </ul>
        </nav>
    );
}

/**
 * Numbered step-by-step instructions.
 * @param props The steps (list items).
 * @returns The list.
 */
export function Steps({ children }: ContentProps) {
    return <ol className={styles.steps}>{children}</ol>;
}

/**
 * Props of {@link Table}.
 */
interface TableProps extends ContentProps {
    /** What the table lists, for screen readers (the text around it says it to everybody else). */
    readonly caption: string;
    /** The titles of the columns. */
    readonly columns: readonly string[];
}

/**
 * A table of three facts or more about each thing (fewer read better as a list). Where the first cell names the row, a page
 * writes it as `<th scope="row">`. On phones each row is a block of its own, its first cell the heading, and the titles of
 * the columns stand over the other cells (`data-label`, set once the rows are drawn: a page writes plain rows).
 * @param props What it lists, its columns and the rows.
 * @returns The table.
 */
export function Table({ caption, columns, children }: TableProps) {
    const body = useRef<HTMLTableSectionElement>(null);
    useEffect(() => {
        for (const row of body.current?.querySelectorAll("tr") ?? []) {
            [...row.cells].forEach((cell, index) => cell.setAttribute("data-label", columns[index] ?? ""));
        }
    });

    return (
        <div className={styles.tableWrap}>
            <table className={styles.table}>
                <caption className={layout.visuallyHidden}>{caption}</caption>
                <thead>
                    <tr>
                        {columns.map((column) => (
                            <th key={column} scope="col">
                                {column}
                            </th>
                        ))}
                    </tr>
                </thead>
                <tbody ref={body}>{children}</tbody>
            </table>
        </div>
    );
}

/**
 * A list of questions with folding answers ({@link Question}).
 * @param props The questions.
 * @returns The list.
 */
export function Faq({ children }: ContentProps) {
    return <div className={styles.faq}>{children}</div>;
}

/**
 * A question of {@link Faq}; its answer unfolds under it.
 * @param props The question.
 * @param props.title The question itself.
 * @param props.children The answer.
 * @returns The question.
 */
export function Question({ title, children }: ContentProps & { readonly title: string }) {
    return <Disclosure title={title}>{children}</Disclosure>;
}

/**
 * Secondary text.
 * @param props The text.
 * @returns The text.
 */
export function Muted({ children }: ContentProps) {
    return <span className={styles.muted}>{children}</span>;
}

/**
 * The kinds of callouts.
 */
type CalloutKind = "tip" | "note" | "warning";

/**
 * The icon of each callout kind.
 */
const calloutIcons: Record<CalloutKind, LucideIcon> = { tip: Lightbulb, note: Info, warning: TriangleAlert };

/**
 * A highlighted remark next to the text.
 * @param props The kind, an optional title and the text.
 * @returns The callout.
 */
function Callout({ kind, title, children }: ContentProps & { readonly kind: CalloutKind; readonly title?: string }) {
    const { t } = useLingui();
    const titles: Record<CalloutKind, string> = { tip: t`Порада`, note: t`Зверніть увагу`, warning: t`Важливо` };
    return (
        <div role="note" className={styles.callout} data-kind={kind}>
            <Icon icon={calloutIcons[kind]} />
            <div>
                <strong className={styles.calloutTitle}>{title ?? titles[kind]}</strong>
                <div className={styles.calloutBody}>{children}</div>
            </div>
        </div>
    );
}

/**
 * A tip that saves the reader time.
 * @param props An optional title and the text.
 * @returns The callout.
 */
export function Tip({ title, children }: ContentProps & { readonly title?: string }) {
    return (
        <Callout kind="tip" title={title}>
            {children}
        </Callout>
    );
}

/**
 * Something worth noticing.
 * @param props An optional title and the text.
 * @returns The callout.
 */
export function Note({ title, children }: ContentProps & { readonly title?: string }) {
    return (
        <Callout kind="note" title={title}>
            {children}
        </Callout>
    );
}

/**
 * A warning: an action that cannot be undone or a mistake that is easy to make.
 * @param props An optional title and the text.
 * @returns The callout.
 */
export function Warning({ title, children }: ContentProps & { readonly title?: string }) {
    return (
        <Callout kind="warning" title={title}>
            {children}
        </Callout>
    );
}

/**
 * Props of a screenshot.
 */
interface FigureProps {
    /** The file in `images/<language>` without its extension; the reader gets the one of their language. */
    readonly name: string;
    /** What the image shows (for screen readers and when it cannot load); never the same words as the caption. */
    readonly alt: string;
    /** The caption under the image: what to notice in it. */
    readonly caption?: ReactNode;
}

/**
 * A screenshot of the cabinet with a caption, never drawn larger than it was taken; a click opens it on the whole screen.
 * @param props The image, its description and the caption.
 * @returns The figure.
 */
export function Figure({ name, alt, caption }: FigureProps) {
    const { t, i18n } = useLingui();
    const viewer = useRef<HTMLDialogElement>(null);
    const { src, width, height } = screenshotOf(i18n.locale, name);

    return (
        <figure className={styles.figure}>
            <button
                type="button"
                className={styles.figureButton}
                onClick={() => viewer.current?.showModal()}
                aria-label={t`Збільшити зображення: ${alt}`}
            >
                <img src={src} alt={alt} width={width} height={height} loading="lazy" decoding="async" className={styles.figureImage} />
                <span className={styles.figureZoom} aria-hidden="true">
                    <Icon icon={ZoomIn} />
                </span>
            </button>
            {caption && <figcaption className={styles.figureCaption}>{caption}</figcaption>}
            {/* A click closes the enlarged picture like Escape, which the native dialog handles from the keyboard. */}
            {/* eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions -- see above */}
            <dialog
                ref={viewer}
                className={styles.viewer}
                aria-label={alt}
                onClick={(event) => {
                    if (event.target === event.currentTarget || event.target instanceof HTMLImageElement) {
                        viewer.current?.close();
                    }
                }}
            >
                <button type="button" className={styles.viewerClose} onClick={() => viewer.current?.close()} aria-label={t`Закрити`}>
                    <Icon icon={X} />
                </button>
                <img src={src} alt={alt} loading="lazy" className={styles.viewerImage} />
            </dialog>
        </figure>
    );
}
