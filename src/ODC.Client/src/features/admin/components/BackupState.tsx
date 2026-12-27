import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import type { BackupOutcome, BackupRunDto, BackupTargetDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Badge, type BadgeTone } from "@/shared/ui/Badge";

/** The names of the outcomes. */
const outcomeNames: Record<BackupOutcome, MessageDescriptor> = {
    Queued: msg({ message: "Очікує", context: "backup" }),
    Running: msg({ message: "Створюється", context: "backup" }),
    Succeeded: msg({ message: "Створено", context: "backup" }),
    Failed: msg({ message: "Не вдалося", context: "backup" }),
    Interrupted: msg({ message: "Перервано", context: "backup" }),
};

/** The tones of the outcomes. */
const outcomeTones: Record<BackupOutcome, BadgeTone> = {
    Queued: "dashed",
    Running: "dashed",
    Succeeded: "outline",
    Failed: "danger",
    Interrupted: "warning",
};

/**
 * Props of {@link BackupOutcomeBadge}.
 */
export interface BackupOutcomeBadgeProps {
    /** The backup. */
    readonly run: BackupRunDto;
}

/**
 * How a backup ended, with the reason of a failure under it.
 * @param props The props.
 * @returns The badge.
 */
export function BackupOutcomeBadge({ run }: BackupOutcomeBadgeProps) {
    const { i18n } = useLingui();
    return (
        <span className={layout.stackSm}>
            <span>
                <Badge tone={run.outcome === "Succeeded" && run.problem ? "warning" : outcomeTones[run.outcome]}>
                    {i18n._(outcomeNames[run.outcome])}
                </Badge>
            </span>
            {run.problem && <span className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>{run.problem}</span>}
        </span>
    );
}

/**
 * Props of {@link BackupTargetBadge}.
 */
export interface BackupTargetBadgeProps {
    /** The platform or an organization with its newest backups. */
    readonly target: BackupTargetDto;
}

/**
 * Whether the backups of the platform or of an organization are in order, in a word: the tone never says it alone.
 * @param props The props.
 * @returns The badge.
 */
export function BackupTargetBadge({ target }: BackupTargetBadgeProps) {
    const { t } = useLingui();
    if (target.newest?.outcome === "Queued" || target.newest?.outcome === "Running") {
        return <Badge tone="dashed">{t({ message: "Створюється", context: "backup" })}</Badge>;
    }

    if (target.newest?.outcome === "Failed") {
        return <Badge tone={target.needsAttention ? "danger" : "warning"}>{t`Остання спроба не вдалася`}</Badge>;
    }

    if (!target.newestGood) {
        return <Badge tone={target.needsAttention ? "warning" : "outline"}>{t`Копій ще немає`}</Badge>;
    }

    if (target.needsAttention) {
        return <Badge tone="warning">{target.newestGood.problem ? t`Копія неповна` : t`Копія застаріла`}</Badge>;
    }

    return <Badge tone="outline">{t`Гаразд`}</Badge>;
}
