import { useLingui } from "@lingui/react/macro";
import type { JobDto } from "@/shared/api/schema";
import { Badge } from "@/shared/ui/Badge";
import { isApplying } from "./jobs";

/**
 * Props of {@link JobStateBadge}.
 */
export interface JobStateBadgeProps {
    /** The job. */
    readonly job: JobDto;
}

/**
 * Where an export or an import is, in the words of the person: an import that waits for them stands out, a finished job
 * stays quiet.
 * @param props The props.
 * @returns The badge.
 */
export function JobStateBadge({ job }: JobStateBadgeProps) {
    const { t } = useLingui();
    const isExport = job.direction === "Export";
    switch (job.state) {
        case "Queued":
            return <Badge tone="dashed">{t({ message: "У черзі", context: "job" })}</Badge>;
        case "Running":
            if (isExport) {
                return <Badge tone="dashed">{t({ message: "Готується", context: "job" })}</Badge>;
            }

            return (
                <Badge tone="dashed">
                    {isApplying(job) ? t({ message: "Імпортується", context: "job" }) : t({ message: "Перевіряється", context: "job" })}
                </Badge>
            );
        case "AwaitingConfirmation":
            return job.canConfirm ? (
                <Badge tone="warning">{t({ message: "Чекає на підтвердження", context: "job" })}</Badge>
            ) : (
                <Badge tone="danger">{t({ message: "Є помилки", context: "job" })}</Badge>
            );
        case "Succeeded":
            return (
                <Badge tone="success">
                    {isExport ? t({ message: "Готово", context: "job" }) : t({ message: "Імпортовано", context: "job" })}
                </Badge>
            );
        case "Failed":
            return <Badge tone="danger">{t({ message: "Не вдалося", context: "job" })}</Badge>;
        case "Cancelled":
            return <Badge tone="outline">{t({ message: "Скасовано", context: "job" })}</Badge>;
        case "Expired":
            return <Badge tone="outline">{t({ message: "Файл видалено", context: "job" })}</Badge>;
    }
}
