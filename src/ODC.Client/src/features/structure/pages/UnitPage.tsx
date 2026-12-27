import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, MessageCircle, Network, Pencil, Plus, Users } from "lucide-react";
import { Link, useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import type { UnitDetailsDto, UnitStaffItemDto } from "@/shared/api/schema";
import { unitTypeIcon } from "@/shared/lib/unitTypeIcons";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { EmptyState } from "@/shared/ui/EmptyState";
import { FilterBar } from "@/shared/ui/FilterBar";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonPage, SkeletonTable } from "@/shared/ui/Skeleton";
import { unitQuery, unitStaffQuery } from "@/features/structure/api/structureApi";
import styles from "./structure.module.css";

/**
 * A unit: its place in the structure, nested units and the staff.
 * @returns The page.
 */
export function UnitPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    // A unit that does not exist is the page's own state; other failures are a toast.
    const unit = useQuery({ ...unitQuery(id), meta: { loadErrors: "refusal-is-content" } });

    if (unit.isPending) {
        return <SkeletonPage />;
    }

    // A failed refresh keeps the unit on the page.
    if (isRefusal(unit.error) || !unit.data) {
        return (
            <>
                <PageHeader title={t`Підрозділ`} breadcrumbs={[{ text: t`Структура`, to: "/structure" }, { text: t`Підрозділ` }]} />
                {isRefusal(unit.error) && (
                    <Card>
                        <EmptyState
                            icon={Network}
                            title={t`Підрозділ не знайдено`}
                            text={t`Його могли видалити, або він належить іншій організації.`}
                        >
                            <ButtonLink to="/structure" icon={ArrowLeft}>
                                {t`До структури`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return <UnitView key={unit.data.id} unit={unit.data} />;
}

/**
 * The loaded unit.
 * @param props The unit.
 * @returns The page content.
 */
function UnitView({ unit }: { readonly unit: UnitDetailsDto }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const canManage = hasPermission(user, Permissions.structureManage) && unit.canManage;
    const { edrpou } = unit;

    return (
        <>
            <PageHeader
                title={unit.name}
                subtitle={unit.type.name}
                breadcrumbs={[
                    { text: t`Структура`, to: "/structure" },
                    ...unit.path.map((item) =>
                        item.id === unit.id ? { text: item.name } : { text: item.name, to: `/structure/${item.id}` },
                    ),
                ]}
                actions={
                    canManage && (
                        <>
                            <ButtonLink to={`/admin/units/new?parent=${unit.id}`} variant="secondary" icon={Plus}>
                                {t`Додати підрозділ`}
                            </ButtonLink>
                            <ButtonLink to={`/admin/units/${unit.id}`} variant="secondary" icon={Pencil}>
                                {t`Редагувати`}
                            </ButtonLink>
                        </>
                    )
                }
            >
                <div className={layout.cluster}>
                    <Badge tone="dashed">{unit.code}</Badge>
                    {unit.organization.id !== unit.id && (
                        <Link to={`/structure/${unit.organization.id}`}>
                            <Badge tone="outline">{t`Організація: ${unit.organization.name}`}</Badge>
                        </Link>
                    )}
                    {unit.shortName && <Badge>{unit.shortName}</Badge>}
                    {edrpou && <Badge tone="outline">{t`ЄДРПОУ ${edrpou}`}</Badge>}
                    {!unit.isActive && <Badge tone="danger">{t`Неактивний`}</Badge>}
                </div>
            </PageHeader>

            <div className={layout.stackLg}>
                {unit.children.length > 0 && (
                    <section>
                        <h2 className={styles.sectionTitle}>{t`Вкладені підрозділи`}</h2>
                        <div className={[styles.units, layout.stagger].join(" ")}>
                            {unit.children.map((child) => (
                                <Link key={child.id} className={styles.unit} to={`/structure/${child.id}`}>
                                    <span className={styles.tile}>
                                        <Icon icon={unitTypeIcon(child.type.icon)} />
                                    </span>
                                    <span className={styles.unitBody}>
                                        <span className={styles.unitName}>{child.name}</span>
                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                            {child.type.name} · {t`працівників: ${child.staffCount}`}
                                        </span>
                                    </span>
                                </Link>
                            ))}
                        </div>
                    </section>
                )}

                <section>
                    <h2 className={styles.sectionTitle}>{t`Працівники`}</h2>
                    <Staff unitId={unit.id} />
                </section>
            </div>
        </>
    );
}

/**
 * The staff of a unit: search and pages in the view state.
 * @param props The unit.
 * @returns The list.
 */
function Staff({ unitId }: { readonly unitId: string }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const search = params.get("search") ?? undefined;
    const page = Math.max(1, Number(params.get("page")) || 1);
    const pageSize = pageSizeOf(params);
    const staff = useQuery(unitStaffQuery(unitId, { search, page, pageSize }));

    /**
     * Searches the staff from the first page.
     * @param value The text; an empty one shows everybody.
     */
    function find(value: string): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set("search", value);
        } else {
            next.delete("search");
        }

        next.delete("page");
        setParams(next, { replace: true, preventScrollReset: true });
    }

    const columns: GridColumn<UnitStaffItemDto>[] = [
        {
            key: "name",
            title: t`Працівник`,
            primary: true,
            render: (item) => (
                <span className={layout.row}>
                    <PersonName name={item.fullName} photoId={item.photoId} />
                    {item.isLeadership && <Badge tone="inverse">{t`Керівник`}</Badge>}
                </span>
            ),
        },
        {
            key: "position",
            title: t`Посада`,
            render: (item) => (
                <>
                    {item.position}
                    {!item.isPrimary && <span className={[layout.textXs, layout.muted].join(" ")}> {t`(сумісництво)`}</span>}
                </>
            ),
        },
        {
            key: "email",
            title: t`Електронна пошта`,
            render: (item) => (
                <a className={[layout.link, styles.contact].join(" ")} href={`mailto:${item.email}`}>
                    {item.email}
                </a>
            ),
        },
        {
            key: "phone",
            title: t`Телефон`,
            nowrap: true,
            render: (item) =>
                item.phoneNumber ? (
                    <a className={[layout.link, styles.contact].join(" ")} href={`tel:${item.phoneNumber}`}>
                        {item.phoneNumber}
                    </a>
                ) : (
                    "—"
                ),
        },
    ];

    if (hasPermission(user, Permissions.chatsUse)) {
        columns.push({
            key: "chat",
            title: t`Дії`,
            actions: true,
            render: (item) =>
                item.userId === user.id ? null : (
                    <ButtonLink to={`/chats?with=${item.userId}`} variant="ghost" size="sm" icon={MessageCircle}>
                        {t`Написати`}
                    </ButtonLink>
                ),
        });
    }

    return (
        <>
            {/* Where nobody works there is nobody to search for. */}
            {(search !== undefined || staff.data?.totalCount !== 0) && (
                <FilterBar
                    search={<SearchInput compact value={search ?? ""} placeholder={t`Пошук працівника`} onSearch={find} />}
                    filtered={search !== undefined}
                    found={staff.data?.totalCount}
                />
            )}
            {staff.isPending && <SkeletonTable columns={2} avatar />}
            {staff.data && (
                <DataGrid
                    columns={columns}
                    result={staff.data}
                    rowKey={(item) => `${item.userId}:${item.position}:${item.isPrimary}`}
                    caption={t`Працівники підрозділу`}
                    emptyIcon={Users}
                    emptyTitle={search === undefined ? t`У підрозділі ще немає працівників` : t`Працівників не знайдено`}
                    emptyAction={search !== undefined && <ResetFilters onReset={() => find("")} />}
                />
            )}
        </>
    );
}
