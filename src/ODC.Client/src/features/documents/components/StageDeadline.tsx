import { Plural, useLingui } from "@lingui/react/macro";
import type { DocumentDetailsDto, DocumentStageDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { daysWaiting } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { MoveDeadline } from "./MoveDeadline";
import styles from "./StageDeadline.module.css";

/**
 * Props of {@link StageDeadline}.
 */
export interface StageDeadlineProps {
    /** The document. */
    readonly document: DocumentDetailsDto;
    /** The stage. */
    readonly stage: DocumentStageDto;
}

/**
 * The deadline of a stage: of the current one its day, how far it is, and the button that changes it; of a stage still to
 * come the days it will have.
 * @param props The props.
 * @returns The row, or nothing for a stage without a deadline.
 */
export function StageDeadline({ document, stage }: StageDeadlineProps) {
    const { t } = useLingui();
    const movable = stage.isCurrent && document.actions.canMoveDeadline;
    const ahead = !stage.isCurrent && stage.participants.some((participant) => participant.status === "Pending");
    const day = stage.dueAt ? formatDay(stage.dueAt) : null;
    const limit = stage.daysLimit;

    if (!movable && !day && !(ahead && limit)) {
        return null;
    }

    return (
        <div className={styles.row}>
            {stage.dueAt && day && (
                <>
                    <span className={layout.textSm}>{t`до ${day}`}</span>
                    <DeadlineBadge dueAt={stage.dueAt} />
                </>
            )}
            {ahead && limit && (
                <span className={[layout.textSm, layout.muted].join(" ")}>
                    <Plural
                        value={limit}
                        one="Строк: # день від початку етапу"
                        few="Строк: # дні від початку етапу"
                        many="Строк: # днів від початку етапу"
                        other="Строк: # дня від початку етапу"
                    />
                </span>
            )}
            {movable && <MoveDeadline document={document} stage={stage} />}
        </div>
    );
}

/**
 * How long the document has been waiting for a participant.
 * @param props The props.
 * @param props.since Since when it waits; null when it does not.
 * @returns The words after their state, or nothing on the first day.
 */
export function WaitingDays({ since }: { readonly since: string | null }) {
    const days = since ? daysWaiting(since) : 0;
    return (
        days > 0 && (
            <>
                {" · "}
                <Plural value={days} one="чекає # день" few="чекає # дні" many="чекає # днів" other="чекає # дня" />
            </>
        )
    );
}
