import { useLingui } from "@lingui/react/macro";
import { useEffect, useEffectEvent, useRef, useState, type CSSProperties } from "react";
import layout from "@/shared/styles/layout.module.css";
import type { PageSize, PdfDocument } from "./pdfDocument";
import styles from "./PdfViewer.module.css";

/**
 * Props of {@link PdfPage}.
 */
export interface PdfPageProps {
    /** The open file. */
    readonly file: PdfDocument;
    /** The page number, from 1. */
    readonly number: number;
    /** The size of the page in the file. */
    readonly size: PageSize;
    /** Its width on the screen, in CSS pixels. */
    readonly width: number;
    /** Whether the page is in the window or close to it: only such pages are drawn. */
    readonly near: boolean;
    /** Called when a part of the page, or all of it, could not be drawn. */
    readonly onIncomplete: (number: number) => void;
    /** Called when a layer hides something of the page. */
    readonly onLayersHidden: () => void;
}

/**
 * Gives the memory of a canvas back at once: Safari keeps that of a removed one until it collects garbage, and stops
 * drawing once all canvases together take too much.
 * @param canvas The canvas nobody sees any more.
 */
function releaseCanvas(canvas: HTMLCanvasElement): void {
    canvas.width = 0;
    canvas.height = 0;
}

/**
 * Takes the picture and the text of a page away.
 * @param host The element that holds them.
 */
function clearSheet(host: HTMLElement): void {
    host.querySelectorAll("canvas").forEach(releaseCanvas);
    host.replaceChildren();
}

/**
 * A page of the file: a sheet of its size at once, the picture and the text when it comes near the window. A new size
 * keeps the old picture, stretched, until the new one is ready.
 * @param props The props.
 * @returns The page.
 */
export function PdfPage({ file, number, size, width, near, onIncomplete, onLayersHidden }: PdfPageProps) {
    const { t } = useLingui();
    const sheet = useRef<HTMLDivElement>(null);
    const [state, setState] = useState<"blank" | "text" | "picture" | "failed">("blank");

    const report = useEffectEvent(() => onIncomplete(number));
    const reportLayers = useEffectEvent(() => onLayersHidden());

    useEffect(() => {
        const host = sheet.current;
        if (!near || !host) {
            return;
        }

        const drawing = new AbortController();
        file.draw(number, width, drawing.signal).then(
            ({ canvas, text, hasText, complete, hidesLayers }) => {
                if (drawing.signal.aborted) {
                    releaseCanvas(canvas);
                    return;
                }

                canvas.className = styles.canvas ?? "";
                // The text says the same to a screen reader.
                canvas.setAttribute("aria-hidden", "true");
                text.className = styles.text ?? "";
                clearSheet(host);
                host.append(canvas, text);
                setState(hasText ? "text" : "picture");
                if (!complete) {
                    report();
                }

                if (hidesLayers) {
                    reportLayers();
                }
            },
            () => {
                if (!drawing.signal.aborted) {
                    clearSheet(host);
                    setState("failed");
                    report();
                }
            },
        );
        return () => drawing.abort();
    }, [file, number, width, near]);

    useEffect(() => {
        const host = sheet.current;
        if (!near || !host) {
            return;
        }

        // A page far from the window gives its canvas back: a long file would take gigabytes.
        return () => clearSheet(host);
    }, [near]);

    const count = file.pages.length;
    const place: CSSProperties & Record<"--total-scale-factor", number> = {
        width,
        height: (width * size.height) / size.width,
        // The text layer of pdf.js sizes itself by it, so the text follows a new size before the page is drawn again.
        "--total-scale-factor": width / size.width,
    };
    return (
        <div className={styles.page} role="group" aria-label={t`Сторінка ${number} з ${count}`} data-page={number} style={place}>
            <div ref={sheet} />
            {near && state === "picture" && (
                <p className={layout.visuallyHidden}>{t`На цій сторінці немає тексту, який можна прочитати вголос: це зображення.`}</p>
            )}
            {near && state === "failed" && (
                <p className={styles.failed}>{t`Не вдалося показати цю сторінку. Завантажте файл, щоб її прочитати.`}</p>
            )}
        </div>
    );
}
