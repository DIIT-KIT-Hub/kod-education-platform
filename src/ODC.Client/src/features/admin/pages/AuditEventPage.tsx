import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, History, ListFilter } from "lucide-react";
import type { ReactNode } from "react";
import { useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import type { AuditEntryDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { useAuthContext } from "@/shared/session/session";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { auditEntryQuery } from "@/features/admin/api/adminApi";
import { AuditChanges } from "@/features/admin/components/AuditChanges";
import { auditEntityName, auditEventName } from "@/features/admin/lib/auditEvents";
import styles from "./AuditEventPage.module.css";

/**
 * One event of the audit log, whatever it is about: who did it, when and from where, and everything it changed, each
 * thing before and after. The log leads here by a press on a row; the address may be passed on to another auditor.
 * @returns The page.
 */
export function AuditEventPage() {
    const { t } = useLingui();
    const { trail = "", id = "" } = useParams();
    const breadcrumbs = [...useAdminCrumbs(), { text: t`Журнал аудиту`, to: "/admin/audit" }];
    const entry = useQuery(auditEntryQuery(trail, id));

    if (entry.isPending) {
        return <SkeletonPage />;
    }

    if (!entry.data) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast.
        return (
            <>
                <PageHeader title={t`Подія аудиту`} breadcrumbs={breadcrumbs} />
                {isRefusal(entry.error) && (
                    <Card>
                        <EmptyState
                            icon={History}
                            title={t`Подію не знайдено`}
                            text={t`Такого запису немає в журналі, або у Вас немає до нього доступу.`}
                        >
                            <ButtonLink to="/admin/audit" icon={ArrowLeft}>
                                {t`До журналу`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <>
            <PageHeader
                title={auditEventName(entry.data, t)}
                subtitle={formatDateTime(entry.data.occurredAt)}
                breadcrumbs={breadcrumbs}
                actions={
                    entry.data.traceId && (
                        <ButtonLink to={`/admin/audit?search=${entry.data.traceId}`} variant="secondary" icon={ListFilter}>
                            {t`Усі події запиту`}
                        </ButtonLink>
                    )
                }
            />
            <div className={layout.stackLg}>
                <EventFacts entry={entry.data} />
                <AuditChanges entry={entry.data} />
            </div>
        </>
    );
}

/**
 * What is known of an event beside its changes.
 * @param props The props.
 * @param props.entry The entry.
 * @returns The card.
 */
function EventFacts({ entry }: { readonly entry: AuditEntryDto }) {
    const { t } = useLingui();
    const { organizations } = useAuthContext();
    const organization = organizations.find((item) => item.code === entry.organizationCode);
    const trail = entry.organizationCode
        ? organization
            ? `${organization.shortName ?? organization.name} (${entry.organizationCode})`
            : entry.organizationCode
        : t`Платформа`;

    return (
        <Card title={t`Про подію`}>
            <dl className={styles.facts}>
                <Fact term={t`Користувач`}>
                    {entry.userName ? (
                        <PersonName name={entry.userName} photoId={entry.person?.photoId} meta={entry.person?.workplace} />
                    ) : entry.ipAddress ? (
                        t`Без входу до кабінету`
                    ) : (
                        // Without an address nobody asked for it: the server's own work.
                        t`Система`
                    )}
                </Fact>
                <Fact term={t({ message: "Журнал", context: "audit" })}>{trail}</Fact>
                <Fact term={t`IP-адреса`}>{entry.ipAddress}</Fact>
                <Fact term={t`Програма`} wide>
                    {entry.userAgent}
                </Fact>
                <Fact term={entry.action === "data.changed" ? t`Команда сервера` : t`Деталі`} wide>
                    {entry.details}
                </Fact>
                <Fact term={t`Об'єкт`}>{entry.entityType && auditEntityName(entry.entityType, t)}</Fact>
                <Fact term={t`Ідентифікатор об'єкта`}>{entry.entityId && <code className={styles.code}>{entry.entityId}</code>}</Fact>
                <Fact term={t`Код запиту`}>{entry.traceId && <code className={styles.code}>{entry.traceId}</code>}</Fact>
                <Fact term={t`Код події`}>
                    <code className={styles.code}>{entry.action}</code>
                </Fact>
            </dl>
        </Card>
    );
}

/**
 * One fact with its name; nothing for a fact the entry does not hold.
 * @param props The props.
 * @param props.term What the fact is.
 * @param props.wide Takes the whole row: a text of any length.
 * @param props.children The fact.
 * @returns The pair.
 */
function Fact({ term, wide = false, children }: { readonly term: string; readonly wide?: boolean; readonly children: ReactNode }) {
    if (children === null || children === undefined || children === "") {
        return null;
    }

    return (
        <div data-wide={wide || undefined}>
            <dt>{term}</dt>
            <dd>{children}</dd>
        </div>
    );
}
