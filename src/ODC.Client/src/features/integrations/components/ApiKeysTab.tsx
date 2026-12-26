import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { apiKeyOptionsQuery, apiKeysQuery, integrationKeys, memberKeysQuery } from "@/features/integrations/api/integrationsApi";
import { isInForce } from "@/features/integrations/lib/display";
import { ApiKeyDialog } from "./ApiKeyDialog";
import { ApiKeyTable } from "./ApiKeyTable";
import { McpSetup } from "./McpSetup";
import { SecretDialog } from "./SecretDialog";
import styles from "./integrations.module.css";

/**
 * The person's own API keys: the list, the form of a new one and the key itself, shown once.
 * @returns The tab.
 */
export function ApiKeysTab() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const keys = useQuery(apiKeysQuery);
    const options = useQuery(apiKeyOptionsQuery);
    const [creating, setCreating] = useState(false);
    const [created, setCreated] = useState<{ readonly token: string; readonly forAssistant: boolean } | null>(null);

    if (keys.isPending || options.isPending) {
        return <SkeletonTable rows={3} columns={4} />;
    }

    if (!keys.data || !options.data) {
        // The reason is a toast (the query client).
        return null;
    }

    const most = options.data.maxPerPerson;
    const full = keys.data.filter((key) => isInForce(key)).length >= most;
    const possible = options.data.canCreate && options.data.scopes.length > 0;
    const create = possible && !full && (
        <Button icon={Plus} onClick={() => setCreating(true)}>
            {t`Створити ключ`}
        </Button>
    );

    return (
        <div className={layout.stack}>
            <div className={styles.intro}>
                <p className={layout.muted}>
                    {!options.data.canCreate
                        ? t`Створити ключ можна лише в організації, де Ви працюєте.`
                        : !possible
                          ? t`Ключ може мати лише Ваші дозволи на документи чи структуру, а в цій організації їх у Вас немає.`
                          : full
                            ? t`Чинних ключів уже ${most} — це найбільша кількість. Щоб створити новий, відкличте зайвий.`
                            : t`Ключ дає програмі доступ від Вашого імені. Відкличте його, щойно він стане непотрібним.`}
                </p>
                {keys.data.length > 0 && create}
            </div>
            <ApiKeyTable
                keys={keys.data}
                emptyText={t`Створіть ключ, якщо інша програма має працювати з документами кабінету.`}
                emptyAction={create}
            />
            <ApiKeyDialog
                open={creating}
                options={options.data}
                onClose={() => setCreating(false)}
                onCreated={(token, forAssistant) => {
                    setCreating(false);
                    setCreated({ token, forAssistant });
                    void queryClient.invalidateQueries({ queryKey: integrationKeys.keys });
                }}
            />
            <SecretDialog
                secret={created?.token ?? null}
                title={t`Ключ створено`}
                text={t`Скопіюйте його в налаштування програми.`}
                onClose={() => setCreated(null)}
            >
                {created?.forAssistant && <McpSetup token={created.token} />}
            </SecretDialog>
        </div>
    );
}

/**
 * The API keys of the organization's people, for whoever manages their accounts.
 * @returns The tab.
 */
export function MemberKeysTab() {
    const { t } = useLingui();
    const keys = useQuery(memberKeysQuery);
    if (keys.isPending) {
        return <SkeletonTable rows={3} columns={4} />;
    }

    return (
        keys.data && (
            <div className={layout.stack}>
                <p
                    className={layout.muted}
                >{t`Ключі, які працюють у цій організації. Самих ключів не бачить ніхто, але їх можна відкликати.`}</p>
                <ApiKeyTable keys={keys.data} members emptyText={t`Працівники цієї організації не створювали ключів.`} />
            </div>
        )
    );
}
