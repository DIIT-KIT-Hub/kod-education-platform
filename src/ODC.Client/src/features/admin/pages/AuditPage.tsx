import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { History } from "lucide-react";
import type { AuditEntryDto } from "@/shared/api/schema";
import { auditActionNames, auditCategories } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { DatePicker } from "@/shared/ui/DatePicker";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { hasPermission, Permissions, useAuthContext, useCurrentUser } from "@/shared/session/session";
import { auditQuery } from "@/features/admin/api/adminApi";
import { AuditChanges } from "@/features/admin/components/AuditChanges";
import { useListParams } from "@/features/admin/hooks/useListParams";
import styles from "./admin.module.css";

/**
 * The audit log: sign-ins, changes of rights and accounts, document actions, each with what it changed (the entities
 * before and after); filtered by category, dates and text. An
 * organization's auditor reads the trail of the organization of the page; only a platform administrator chooses among
 * every trail and the platform's own.
 * @returns The page.
 */
export function AuditPage() {
    const { t } = useLingui();
    const { list, get, setFilter } = useListParams(50);
    const from = get("from");
    const to = get("to");
    const trail = get("trail");
    const { organizations } = useAuthContext();
    const everyTrail = hasPermission(useCurrentUser(), Permissions.administrationAll);
    const categories = auditCategories.filter((item) => everyTrail || !item.platform);
    const category = categories.find((item) => item.prefix === get("category"))?.prefix;
    const entries = useQuery(auditQuery({ ...list, category, from, to, trail }));

    const columns: GridColumn<AuditEntryDto>[] = [
        { key: "time", title: t`Час`, sortKey: "occurred", nowrap: true, render: (entry) => formatDateTime(entry.occurredAt) },
        {
            key: "event",
            title: t`Подія`,
            primary: true,
            render: (entry) => {
                const name = Object.hasOwn(auditActionNames, entry.action) ? auditActionNames[entry.action] : undefined;
                const eventName = name ? t(name) : entry.action;
                return (
                    <span className={layout.stackSm}>
                        <span className={layout.strong}>{eventName}</span>
                        {entry.details && entry.action !== "data.changed" && (
                            <span className={[layout.textSm, layout.muted].join(" ")}>{entry.details}</span>
                        )}
                        <AuditChanges entry={entry} eventName={eventName} />
                    </span>
                );
            },
        },
        {
            key: "user",
            title: t`Користувач`,
            render: (entry) => {
                if (entry.userName) {
                    return (
                        <span className={styles.auditPerson}>
                            <PersonName name={entry.userName} photoId={entry.person?.photoId} meta={entry.person?.workplace} />
                        </span>
                    );
                }

                // Without an address nobody asked for it: the server's own work (a reaction to an event, an operator's command).
                return entry.ipAddress ? "—" : t`Система`;
            },
        },
        ...(everyTrail
            ? [
                  {
                      key: "organization",
                      title: t`Журнал`,
                      nowrap: true,
                      render: (entry: AuditEntryDto) => entry.organizationCode ?? t`Платформа`,
                  },
              ]
            : []),
        { key: "ip", title: "IP", render: (entry) => entry.ipAddress ?? "—" },
    ];

    return (
        <>
            <PageHeader
                title={t`Журнал аудиту`}
                subtitle={
                    everyTrail
                        ? t`Входи до кабінету, зміни прав і облікових записів, дії з документами.`
                        : t`Зміни посад, прав і структури та дії з документами Вашої організації.`
                }
                breadcrumbs={[{ text: t`Адміністрування`, to: "/admin" }, { text: t`Журнал аудиту` }]}
            />

            <div className={[styles.toolbar, styles.rich].join(" ")}>
                <SearchInput
                    value={list.search ?? ""}
                    placeholder={t`Користувач, деталі або IP`}
                    onSearch={(value) => setFilter("search", value)}
                />
                {everyTrail && (
                    <div className={styles.filter}>
                        <Select
                            compact
                            aria-label={t`Журнал`}
                            value={trail ?? ""}
                            onChange={(value) => setFilter("trail", value)}
                            options={[
                                { value: "", label: t`Усі журнали` },
                                { value: "platform", label: t`Платформа` },
                                ...organizations.map((organization) => ({
                                    value: organization.code,
                                    label: organization.shortName ?? organization.name,
                                })),
                            ]}
                        />
                    </div>
                )}
                <div className={styles.filter}>
                    <Select
                        compact
                        aria-label={t`Категорія`}
                        value={category ?? ""}
                        onChange={(value) => setFilter("category", value)}
                        options={[
                            { value: "", label: t`Усі події` },
                            ...categories.map((item) => ({ value: item.prefix, label: t(item.name) })),
                        ]}
                    />
                </div>
                <div className={styles.period}>
                    <div className={styles.filter}>
                        <DatePicker
                            compact
                            aria-label={t`З дати`}
                            placeholder={t`З дати`}
                            value={from ?? ""}
                            max={to}
                            onChange={(value) => setFilter("from", value)}
                        />
                    </div>
                    <div className={styles.filter}>
                        <DatePicker
                            compact
                            aria-label={t`По дату`}
                            placeholder={t`По дату`}
                            value={to ?? ""}
                            min={from}
                            onChange={(value) => setFilter("to", value)}
                        />
                    </div>
                </div>
            </div>

            {entries.isPending && <SkeletonTable rows={8} columns={3} />}
            {entries.data && (
                <DataGrid
                    columns={columns}
                    result={entries.data}
                    rowKey={(entry) => entry.id}
                    caption={t`Журнал аудиту`}
                    emptyIcon={History}
                    emptyTitle={t`Подій не знайдено`}
                />
            )}
        </>
    );
}
