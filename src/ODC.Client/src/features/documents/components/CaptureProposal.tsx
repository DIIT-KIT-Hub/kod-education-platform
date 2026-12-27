import { useLingui } from "@lingui/react/macro";
import { useRef } from "react";
import type { CapturedField, CapturedValueDto } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { isRecognized, outcomeOf, reasonTexts, recognizedNote, valuesOf } from "@/features/documents/lib/capture";
import { focusControlOf } from "@/features/documents/lib/captureFocus";
import { CaptureLevelBadge } from "./CaptureLevelBadge";
import styles from "./Capture.module.css";

/**
 * Props of {@link CaptureProposal}.
 */
export interface CaptureProposalProps {
    /** What was read from the file. */
    readonly reading: CaptureReading;
    /** Tells the field from the others of the form (what was put away is remembered by it). */
    readonly slot: string;
    /** What the field means. */
    readonly field: CapturedField;
    /** The name of the field, for the names of the buttons. */
    readonly label: string;
    /** What the field holds now. */
    readonly current: string;
    /** Turns a value into what the field holds; null for one it cannot take. */
    readonly textOf?: ((value: CapturedValueDto) => string | null) | undefined;
    /** Puts a value into the field: only by the button. */
    readonly onTake: (text: string, value: CapturedValueDto) => void;
}

/**
 * What the file says about a field, right under its control: values to take while the field is empty, a line of text when
 * it holds something else, and nothing when they agree. The value gets into the field only by «Взяти»; the focus goes back
 * to the control, since the pressed button is gone.
 * @param props The props.
 * @returns The proposal, or nothing.
 */
export function CaptureProposal({ reading, slot, field, label, current, textOf, onTake }: CaptureProposalProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const { capture, dismissed } = reading;
    const outcome = capture && !dismissed.has(slot) ? outcomeOf(valuesOf(capture, field), { current, textOf }) : null;
    if (!capture || !outcome) {
        return null;
    }

    if (outcome.kind === "note") {
        const found = outcome.value.display;
        return (
            <p className={styles.note}>
                {t`У файлі: ${found}`}
                {isRecognized(capture, outcome.value) && ` · ${t(recognizedNote)}`}
            </p>
        );
    }

    const last = outcome.offers.length - 1;
    return (
        <div ref={root} className={styles.proposal} role="group" aria-label={t`Знайдено у файлі: ${label}`}>
            {outcome.offers.map(({ value, text }, index) => {
                const shown = value.display;
                const reasons = reasonTexts(value.reasons).map((reason) => t(reason));
                if (isRecognized(capture, value)) {
                    reasons.unshift(t(recognizedNote));
                }

                return (
                    <div key={`${value.value} ${value.counterpartyId ?? ""}`}>
                        <div className={styles.head}>
                            <span className={styles.value}>{shown}</span>
                            <CaptureLevelBadge level={value.level} />
                            <span className={styles.tools}>
                                <Button
                                    variant="secondary"
                                    size="sm"
                                    aria-label={t`Взяти: ${label}, ${shown}`}
                                    onClick={() => {
                                        focusControlOf(root.current);
                                        onTake(text, value);
                                    }}
                                >
                                    {t`Взяти`}
                                </Button>
                                {index === last && (
                                    <Button
                                        variant="ghost"
                                        size="sm"
                                        aria-label={t`Прибрати пропозицію: ${label}`}
                                        onClick={() => {
                                            focusControlOf(root.current);
                                            reading.dismiss(slot);
                                        }}
                                    >
                                        {t`Прибрати`}
                                    </Button>
                                )}
                            </span>
                        </div>
                        {reasons.length > 0 && <p className={styles.why}>{reasons.join("; ")}</p>}
                        {value.snippet && <p className={styles.snippet}>«{value.snippet}»</p>}
                    </div>
                );
            })}
        </div>
    );
}
