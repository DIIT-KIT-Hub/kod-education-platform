import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { History } from "lucide-react";
import type { AuditEntryDto } from "@/shared/api/schema";
import { auditEntityNames } from "@/shared/i18n/auditNames";
import { auditActionNames, auditCategories } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { Button } from "@/shared/ui/Button";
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
import { ResetFilters } from "@/features/admin/components/ResetFilters";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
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
    const hub = useAdminCrumbs();
    const { list, get, setFilter, filtered, narrowed, reset } = useListParams();
    const from = get("from");
    const to = get("to");
    const trail = get("trail");
    const { organizations } = useAuthContext();
    const everyTrail = hasPermission(useCurrentUser(), Permissions.administrationAll);
    const categories = auditCategories.filter((item) => everyTrail || !item.platform);
    const category = categories.find((item) => item.prefix === get("category"))?.prefix;
    const entries = useQuery(auditQuery({ ...list, category, from, to, trail }));

    /**
     * The line under the name of an event: its details, or — for a change nobody gave a name of its own — the kinds of
     * things it changed (its details name a command of the server, which tells the reader nothing).
     * @param entry The entry.
     * @returns The line, if there is anything to say.
     */
    function aboutOf(entry: AuditEntryDto): string | null {
        if (entry.action !== "data.changed") {
            return entry.details;
        }

        const kinds = entry.changes
            .filter((change) => change.state !== "Truncated")
            .map(({ entity }) => {
                const name = Object.hasOwn(auditEntityNames, entity) ? auditEntityNames[entity] : undefined;
                return name ? t(name) : entity;
            });
        return [...new Set(kinds)].join(", ");
    }

    const columns: GridColumn<AuditEntryDto>[] = [
        { key: "time", title: t`Час`, sortKey: "occurred", nowrap: true, render: (entry) => formatDateTime(entry.occurredAt) },
        {
            key: "event",
            title: t`Подія`,
            primary: true,
            render: (entry) => {
                const name = Object.hasOwn(auditActionNames, entry.action) ? auditActionNames[entry.action] : undefined;
                const eventName = name ? t(name) : entry.action;
                const about = aboutOf(entry);
                return (
                    <span className={layout.stackSm}>
                        <span className={layout.strong}>{eventName}</span>
                        {about && <span className={[layout.textSm, layout.muted].join(" ")}>{about}</span>}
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
        {
            key: "ip",
            title: "IP",
            nowrap: true,
            render: (entry) => (
                <span className={styles.origin}>
                    <span title={entry.userAgent ?? undefined}>{entry.ipAddress ?? "—"}</span>
                    {entry.traceId && (
                        // The request that wrote the entry (the code a person reads in an error message): every event of it.
                        <Button
                            variant="ghost"
                            size="sm"
                            className={layout.mono}
                            title={t`Показати всі події запиту ${entry.traceId}`}
                            onClick={() => setFilter("search", entry.traceId ?? "")}
                        >
                            {entry.traceId.slice(0, 8)}
                        </Button>
                    )}
                </span>
            ),
        },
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
                breadcrumbs={[...hub, { text: t`Журнал аудиту` }]}
            />

            <div className={[styles.toolbar, styles.rich].join(" ")}>
                <SearchInput
                    value={list.search ?? ""}
                    placeholder={t`Користувач, деталі, IP або код запиту`}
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
                {narrowed && (
                    <div className={styles.toolActions}>
                        <ResetFilters quiet onReset={reset} />
                    </div>
                )}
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
                    emptyAction={filtered && <ResetFilters onReset={reset} />}
                />
            )}
        </>
    );
}
