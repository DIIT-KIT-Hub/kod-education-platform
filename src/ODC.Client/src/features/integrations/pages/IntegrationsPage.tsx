import { useLingui } from "@lingui/react/macro";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { ApiKeysTab, MemberKeysTab } from "@/features/integrations/components/ApiKeysTab";
import { ScimTab } from "@/features/integrations/components/ScimTab";
import { WebhooksTab } from "@/features/integrations/components/WebhooksTab";

/**
 * The integrations: one's own API keys, those of the organization's people and the organization's webhooks, a tab for each
 * the person may open.
 * @returns The page.
 */
export function IntegrationsPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params] = useViewParams();
    const tabs = [
        { id: "keys", title: t`Ключі API`, permission: Permissions.integrationsUse, content: <ApiKeysTab /> },
        { id: "webhooks", title: t`Вебхуки`, permission: Permissions.integrationsManage, content: <WebhooksTab /> },
        { id: "members", title: t`Ключі працівників`, permission: Permissions.usersManage, content: <MemberKeysTab /> },
        { id: "scim", title: t`Облікові записи (SCIM)`, permission: Permissions.usersManage, content: <ScimTab /> },
    ].filter((tab) => hasPermission(user, tab.permission));
    const current = tabs.find((tab) => tab.id === params.get("tab")) ?? tabs[0];

    return (
        <>
            <PageHeader
                title={t`Інтеграції`}
                subtitle={t`Зв'язок кабінету з іншими програмами Вашої організації.`}
                width="wide"
            />
            {tabs.length > 1 && (
                <Tabs label={t`Розділи інтеграцій`}>
                    {tabs.map((tab) => (
                        <Tab key={tab.id} to={`/integrations?tab=${tab.id}`} active={tab.id === current?.id}>
                            {tab.title}
                        </Tab>
                    ))}
                </Tabs>
            )}
            {current?.content}
        </>
    );
}
