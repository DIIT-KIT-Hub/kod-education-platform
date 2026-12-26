import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { DatabaseBackup, History } from "lucide-react";
import type { OrganizationState } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { backupStatusQuery, isUnderWay } from "@/features/admin/api/backupsApi";
import { useBackupRequest } from "@/features/admin/hooks/useBackupRequest";
import { BackupTargetBadge } from "./BackupState";

/**
 * Props of {@link OrganizationBackupCard}.
 */
export interface OrganizationBackupCardProps {
    /** The organization. */
    readonly organization: { readonly id: string; readonly state: OrganizationState };
}

/**
 * The newest backup of an organization, with the button that asks for another one. An organization being created or
 * deleted has none to show.
 * @param props The props.
 * @returns The card, or nothing.
 */
export function OrganizationBackupCard({ organization }: OrganizationBackupCardProps) {
    const { t } = useLingui();
    const backedUp = organization.state === "Active" || organization.state === "Suspended";
    const status = useQuery({ ...backupStatusQuery, enabled: backedUp });
    const { busy, request } = useBackupRequest();
    if (!backedUp) {
        return null;
    }

    const target = status.data?.targets.find((item) => item.organizationId === organization.id);
    const good = target?.newestGood;
    return (
        <Card
            title={t`Резервна копія`}
            actions={
                <>
                    <ButtonLink to={`/admin/backups?target=${organization.id}`} variant="ghost" size="sm" iconEnd={History}>
                        {t`Усі копії`}
                    </ButtonLink>
                    <Button
                        variant="secondary"
                        size="sm"
                        icon={DatabaseBackup}
                        busy={busy !== null}
                        disabled={!target || isUnderWay(target.newest)}
                        onClick={() => void request(organization.id)}
                    >
                        {t`Створити резервну копію зараз`}
                    </Button>
                </>
            }
        >
            {status.isPending && <SkeletonText />}
            {target && (
                <DescriptionList
                    items={[
                        [t`Статус`, <BackupTargetBadge target={target} />],
                        [t`Остання вдала копія`, good ? formatDateTime(good.startedAt) : "—"],
                        [t`Розмір`, typeof good?.sizeBytes === "number" ? formatFileSize(good.sizeBytes) : "—"],
                        [t`Перевірено читанням`, good?.verifiedAt ? formatDateTime(good.verifiedAt) : t`Ні`],
                    ]}
                />
            )}
            {status.data && !target && <p className={[layout.textSm, layout.muted].join(" ")}>{t`Відомостей про копії ще немає.`}</p>}
        </Card>
    );
}
