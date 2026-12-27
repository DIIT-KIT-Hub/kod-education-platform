import { useLingui } from "@lingui/react/macro";
import { useRef } from "react";
import type { TypeSuggestionDto } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { recognizedNote, typeOutcomeOf } from "@/features/documents/lib/capture";
import { focusControlOf } from "@/features/documents/lib/captureFocus";
import { CaptureLevelBadge } from "./CaptureLevelBadge";
import styles from "./Capture.module.css";

/** The name what was put away is remembered by. */
const slot = "type";

/**
 * Props of {@link TypeProposal}.
 */
export interface TypeProposalProps {
    /** What was read from the file. */
    readonly reading: CaptureReading;
    /** The types the form offers. */
    readonly offered: readonly string[];
    /** The type of the form, "" for none. */
    readonly current: string;
    /** Whether a person chose it: a new document begins with a type nobody chose. */
    readonly isChosen: boolean;
    /** Chooses a type exactly as the list above does. */
    readonly onTake: (typeId: string) => void;
}

/**
 * The type the file looks like, right under the choice of the type; two equally likely ones stand side by side.
 * @param props The props.
 * @returns The proposal, or nothing.
 */
export function TypeProposal({ reading, offered, current, isChosen, onTake }: TypeProposalProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const { capture, dismissed } = reading;
    const outcome = capture && !dismissed.has(slot) ? typeOutcomeOf(capture.types, new Set(offered), current, isChosen) : null;
    if (!capture || !outcome) {
        return null;
    }

    const names = outcome.types.map((type) => type.name).join(", ");
    if (outcome.kind === "note") {
        return <p className={styles.note}>{t`Файл схожий на: ${names}`}</p>;
    }

    /**
     * Why the file looks like a type.
     * @param type The type.
     * @returns The words found, or an empty text.
     */
    function why(type: TypeSuggestionDto): string {
        const signs = type.signs.map((sign) => `«${sign}»`).join(", ");
        return signs && t`знайдено: ${signs}`;
    }

    /**
     * Chooses a type; the choice itself puts the proposal away.
     * @param typeId The type.
     */
    function take(typeId: string): void {
        focusControlOf(root.current);
        reading.dismiss(slot);
        onTake(typeId);
    }

    const only = outcome.kind === "offer" ? outcome.types[0] : undefined;
    const label = t`Вид документа`;
    return (
        <div ref={root} className={styles.proposal} role="group" aria-label={t`Знайдено у файлі: ${label}`}>
            <div className={styles.head}>
                <span className={styles.value}>{only ? only.name : t`Файл однаково схожий на кілька видів. Оберіть один:`}</span>
                {only && <CaptureLevelBadge level={only.level} />}
                <span className={styles.tools}>
                    {only && (
                        <Button variant="secondary" size="sm" aria-label={t`Взяти: ${label}, ${names}`} onClick={() => take(only.typeId)}>
                            {t`Взяти`}
                        </Button>
                    )}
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
                </span>
            </div>
            {!only && (
                <div className={styles.types}>
                    {outcome.types.map((type) => {
                        const name = type.name;
                        return (
                            <Button
                                key={type.typeId}
                                variant="secondary"
                                size="sm"
                                aria-label={t`Взяти: ${label}, ${name}`}
                                onClick={() => take(type.typeId)}
                            >
                                {name}
                            </Button>
                        );
                    })}
                </div>
            )}
            {capture.source === "Recognized" && <p className={styles.why}>{t(recognizedNote)}</p>}
            {outcome.types.map((type) => {
                const found = why(type);
                return (
                    found && (
                        <p key={type.typeId} className={styles.why}>
                            {only ? found : `${type.name}: ${found}`}
                        </p>
                    )
                );
            })}
        </div>
    );
}
