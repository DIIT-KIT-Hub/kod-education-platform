import type { SignFormat } from "@/shared/signing/client";
import styles from "./FormatScheme.module.css";

/**
 * Props of {@link FormatScheme}.
 */
export interface FormatSchemeProps {
    /** The format to draw. */
    readonly format: SignFormat;
}

/**
 * Props of {@link Sheet}.
 */
interface SheetProps {
    /** The left edge. */
    readonly x: number;
    /** The top edge. */
    readonly y: number;
    /** A mark on the sheet (the kind of file), else lines of text. */
    readonly mark?: string;
}

/**
 * A sheet of a document with a folded corner.
 * @param props The props.
 * @returns The drawing.
 */
function Sheet({ x, y, mark }: SheetProps) {
    return (
        <g transform={`translate(${x} ${y})`}>
            <path className={styles.sheet} d="M4 1h17l9 9v27a3 3 0 0 1-3 3H4a3 3 0 0 1-3-3V4a3 3 0 0 1 3-3Z" />
            <path className={styles.line} d="M21 1v9h9" />
            {mark ? (
                <text className={styles.mark} x="15.5" y="23" textAnchor="middle">
                    {mark}
                </text>
            ) : (
                <path className={styles.line} d="M7 18h17M7 24h17M7 30h9" />
            )}
        </g>
    );
}

/**
 * The seal of a signature.
 * @param props The centre of the seal.
 * @returns The drawing.
 */
function Seal({ x, y }: { readonly x: number; readonly y: number }) {
    return (
        <g transform={`translate(${x} ${y})`}>
            <circle className={styles.seal} r="8.5" />
            <path className={styles.tick} d="m-3.6.2 2.5 2.6L3.8-2.6" />
        </g>
    );
}

/**
 * Where a format keeps the document and its signature: a seal on the sheet (inside the file), beside it (a file of its
 * own) or in a box with the documents (a container). Decorative: the text beside it says the same.
 * @param props The props.
 * @returns The drawing.
 */
export function FormatScheme({ format }: FormatSchemeProps) {
    return (
        <svg className={styles.scheme} viewBox="0 0 88 56" aria-hidden="true">
            {format === "XAdES" && (
                <>
                    <Sheet x={28} y={7} mark="</>" />
                    <Seal x={58} y={41} />
                </>
            )}
            {format === "PAdES" && (
                <>
                    <Sheet x={28} y={7} mark="PDF" />
                    <Seal x={58} y={41} />
                </>
            )}
            {format === "CAdES" && (
                <>
                    <Sheet x={10} y={7} />
                    <path className={styles.line} d="M46 28h8" />
                    <Seal x={67} y={28} />
                </>
            )}
            {(format === "AsicE" || format === "AsicS") && (
                <>
                    <rect className={styles.box} x="3" y="2" width="82" height="52" rx="8" />
                    {format === "AsicE" && <Sheet x={10} y={5} />}
                    <Sheet x={format === "AsicE" ? 21 : 15} y={format === "AsicE" ? 10 : 8} />
                    <Seal x={69} y={28} />
                </>
            )}
        </svg>
    );
}
