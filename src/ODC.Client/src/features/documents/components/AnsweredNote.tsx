import { useLingui } from "@lingui/react/macro";
import { useRef } from "react";
import { Link } from "react-router";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { valuesOf } from "@/features/documents/lib/capture";
import { focusControlOf } from "@/features/documents/lib/captureFocus";
import { CaptureLevelBadge } from "./CaptureLevelBadge";
import styles from "./Capture.module.css";

/** The name what was put away is remembered by. */
const slot = "answer";

/**
 * Tells which document of the organization a letter seems to answer. The form has no field for it, so it is only shown,
 * with a link to look at the document.
 * @param props The reading.
 * @returns The note, or nothing.
 */
export function AnsweredNote({ reading }: { readonly reading: CaptureReading }) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const answered = reading.dismissed.has(slot) ? undefined : valuesOf(reading.capture, "AnswerTo")[0];
    if (!answered) {
        return null;
    }

    const number = answered.display;
    return (
        <div ref={root} className={styles.proposal}>
            <div className={styles.head}>
                <span className={styles.value}>{t`Схоже на відповідь на Ваш документ ${number}`}</span>
                <CaptureLevelBadge level={answered.level} />
                <span className={styles.tools}>
                    <Button
                        variant="ghost"
                        size="sm"
                        aria-label={t`Прибрати підказку про відповідь на документ ${number}`}
                        onClick={() => {
                            focusControlOf(root.current);
                            reading.dismiss(slot);
                        }}
                    >
                        {t`Прибрати`}
                    </Button>
                </span>
            </div>
            {answered.documentId && (
                <div>
                    <Link className={layout.link} to={`/documents/${answered.documentId}`} target="_blank" rel="noreferrer">
                        {t`Відкрити документ`}
                        <span className={layout.visuallyHidden}> {t`(відкриється в новій вкладці)`}</span>
                    </Link>
                </div>
            )}
            {answered.snippet && <p className={styles.snippet}>«{answered.snippet}»</p>}
        </div>
    );
}
