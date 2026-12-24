import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import { toast } from "@/shared/ui/Toast";
import { backupKeys, platformTarget, requestBackup } from "@/features/admin/api/backupsApi";

/**
 * Asks for backups, reports the outcome and reads the backups again.
 * @returns What is being asked for (an organization's identifier or {@link platformTarget}; null: nothing) and the action.
 */
export function useBackupRequest() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState<string | null>(null);

    /**
     * Asks for a backup; nothing while another request is on its way.
     * @param organizationId The organization, or null for the platform.
     */
    async function request(organizationId: string | null): Promise<void> {
        if (busy !== null) {
            return;
        }

        setBusy(organizationId ?? platformTarget);
        try {
            await requestBackup(organizationId);
            toast(t`Резервну копію замовлено: сервер створить її у фоні`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося замовити резервну копію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(null);
        }

        // After a refusal too: somebody else may have asked for the same backup.
        await queryClient.invalidateQueries({ queryKey: backupKeys.all });
    }

    return { busy, request };
}
