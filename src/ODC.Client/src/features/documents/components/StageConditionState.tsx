import { useLingui } from "@lingui/react/macro";
import type { StageConditionDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { describeConditions, type StageOutlook } from "@/features/documents/lib/stageConditions";

/**
 * Props of {@link StageConditionState}.
 */
export interface StageConditionStateProps {
    /** The conditions of the stage. */
    readonly conditions: readonly StageConditionDto[];
    /** Whether the document meets them as the form stands now. */
    readonly outlook: StageOutlook;
    /** Called to keep the stage on the route whatever the document says. */
    readonly onAlways: () => void;
}

/**
 * The condition of a stage in the form of a document: what it asks, whether the stage will be on the route, and a way to keep it
 * there. The conditions themselves are changed only in the base route.
 * @param props The props.
 * @returns The lines.
 */
export function StageConditionState({ conditions, outlook, onAlways }: StageConditionStateProps) {
    const { t } = useLingui();
    const rules = describeConditions(conditions, t);
    return (
        <div className={layout.stackSm}>
            <span className={layout.textSm}>{t`Лише якщо: ${rules}`}</span>
            <div className={layout.cluster}>
                {outlook === "included" && <Badge tone="success">{t`Етап буде в маршруті`}</Badge>}
                {outlook === "skipped" && <Badge tone="dashed">{t`Етап буде пропущено`}</Badge>}
                {outlook === "unknown" && <Badge>{t`Залежить від даних документа`}</Badge>}
                <Button variant="ghost" size="sm" onClick={onAlways}>
                    {t`Завжди включати`}
                </Button>
            </div>
        </div>
    );
}
