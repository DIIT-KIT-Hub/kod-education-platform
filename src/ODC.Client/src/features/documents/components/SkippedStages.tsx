import { useLingui } from "@lingui/react/macro";
import type { SkippedStageDto } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { describeSkip } from "@/features/documents/lib/stageConditions";
import styles from "./SkippedStages.module.css";

/**
 * The stages the document was sent without, and why: nobody on them was asked for anything.
 * @param props The stages.
 * @returns The list, or nothing when the document went the whole route.
 */
export function SkippedStages({ stages }: { readonly stages: readonly SkippedStageDto[] }) {
    const { t } = useLingui();
    return (
        stages.length > 0 && (
            <section className={styles.skipped} aria-label={t`Пропущені етапи`}>
                <h3 className={styles.title}>{t`Пропущено за умовою маршруту`}</h3>
                <ul className={styles.stages}>
                    {stages.map(({ number, places, reasons }) => (
                        <li key={number} className={layout.textSm}>
                            <span className={styles.people}>
                                {places
                                    .map(({ name, role }) => `${name ?? t`обліковий запис недоступний`} (${t(participantRoleNames[role])})`)
                                    .join(", ")}
                            </span>
                            <span>{reasons.map((reason) => describeSkip(reason, t)).join("; ")}</span>
                        </li>
                    ))}
                </ul>
            </section>
        )
    );
}
