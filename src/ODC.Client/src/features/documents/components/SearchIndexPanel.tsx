import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import { formatNumber } from "@/shared/i18n/format";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { toast } from "@/shared/ui/Toast";
import { rebuildSearchIndex, searchIndexQuery } from "@/features/documents/api/searchIndexApi";

/**
 * How many documents of a manager can be found by their text, how many cannot and why, and the button that has the texts read
 * anew.
 * @returns The card, or nothing until the figures are there.
 */
export function SearchIndexPanel() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const index = useQuery(searchIndexQuery).data;
    const [running, setRunning] = useState(false);

    /**
     * Asks, has the texts read anew and reports the outcome.
     */
    async function rebuild(): Promise<void> {
        const agreed = await confirm({
            title: t`Переіндексувати документи?`,
            text: t`Кабінет знову прочитає тексти всіх документів, якими Ви керуєте. Це може тривати довго, але пошук працюватиме й далі.`,
            confirmText: t`Переіндексувати`,
        });
        if (!agreed) {
            return;
        }

        setRunning(true);
        try {
            await rebuildSearchIndex(queryClient);
            toast(t`Переіндексацію розпочато`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося розпочати переіндексацію. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(false);
    }

    if (!index) {
        return null;
    }

    return (
        <Card
            title={t`Пошук у тексті документів`}
            subtitle={t`Кабінет знаходить слова лише в проіндексованих файлах. Сканів без текстового шару він не читає.`}
            actions={
                <Button variant="secondary" size="sm" icon={RefreshCw} busy={running} onClick={() => void rebuild()}>
                    {t`Переіндексувати`}
                </Button>
            }
        >
            <DescriptionList
                items={[
                    [t`Проіндексовано`, formatNumber(index.indexed)],
                    [t`Чекають на індексацію`, formatNumber(index.pending)],
                    [t`Без текстового шару`, formatNumber(index.noText)],
                    [t`Формат не підтримується`, formatNumber(index.unsupported)],
                    [t`Не вдалося прочитати`, formatNumber(index.failed)],
                ]}
            />
        </Card>
    );
}
