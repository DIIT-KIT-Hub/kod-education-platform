import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { notificationSettingsQuery } from "@/features/profile/api/profileApi";
import { NotificationSettingsCard } from "@/features/profile/components/NotificationSettingsCard";
import { ProfileTabs } from "@/features/profile/components/ProfileTabs";

/**
 * How the person is told of notifications outside the cabinet.
 * @returns The page.
 */
export function NotificationSettingsPage() {
    const { t } = useLingui();
    const settings = useQuery(notificationSettingsQuery);

    return (
        <>
            <PageHeader title={t`Налаштування сповіщень`} subtitle={t`Про що надсилати Вам листи й коли.`} />
            <ProfileTabs current="notifications" />
            {settings.isPending && <SkeletonPage variant="form" header={false} />}
            {settings.isError && !settings.data && (
                <Alert tone="danger" title={t`Не вдалося завантажити налаштування`}>
                    <div className={layout.stackSm}>
                        <p>{describeError(settings.error, t`Спробуйте ще раз.`)}</p>
                        <div>
                            <Button variant="secondary" icon={RefreshCw} busy={settings.isFetching} onClick={() => void settings.refetch()}>
                                {t`Спробувати ще раз`}
                            </Button>
                        </div>
                    </div>
                </Alert>
            )}
            {settings.data && <NotificationSettingsCard settings={settings.data} />}
        </>
    );
}
