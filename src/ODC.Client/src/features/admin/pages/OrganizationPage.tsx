import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import {
    ArrowUpRight,
    Building2,
    FileText,
    History,
    MessagesSquare,
    Network,
    Newspaper,
    UserCheck,
    UserRoundX,
    Users,
    UsersRound,
} from "lucide-react";
import { useNavigate, useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import { openInOrganization } from "@/shared/api/organization";
import type { DocumentStatus, OrganizationDetails, OrganizationPerson } from "@/shared/api/schema";
import { auditActionNames, documentStatusNames } from "@/shared/i18n/display";
import { formatAgo, formatDate, formatDateTime, formatFileSize, formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { EmptyState } from "@/shared/ui/EmptyState";
import { List, ListItem } from "@/shared/ui/List";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import { organizationQuery } from "../api";
import { useListParams } from "../components/useListParams";
import { OrganizationActionButtons, useOrganizationActions } from "../components/OrganizationActions";
import { OrganizationStateBadge } from "../components/OrganizationStateBadge";

/** The order of document states in the summary. */
const documentStates: readonly DocumentStatus[] = ["Draft", "InSigning", "Signed", "Rejected", "Archived"];

/**
 * One organization for a platform administrator: its state and actions, key figures (people, activity, documents,
 * structure), its people with their positions, its administrators, the registry, the database and the files, and its
 * latest events. Links lead into the organization itself (a full load at its address).
 * @returns The page.
 */
export function OrganizationPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const details = useQuery(organizationQuery(id));
    const actions = useOrganizationActions(() => navigate("/admin/organizations", { replace: true }));
    const breadcrumbs = [
        { text: t`Адміністрування`, to: "/admin" },
        { text: t`Організації`, to: "/admin/organizations" },
    ];

    if (isRefusal(details.error)) {
        return (
            <>
                <PageHeader title={t`Організацію не знайдено`} breadcrumbs={breadcrumbs} />
                <EmptyState icon={Building2} title={t`Організацію не знайдено`} text={t`Можливо, її видалено.`}>
                    <ButtonLink to="/admin/organizations" variant="secondary">
                        {t`До організацій`}
                    </ButtonLink>
                </EmptyState>
            </>
        );
    }

    const organization = details.data;
    if (!organization) {
        return (
            <>
                <PageHeader title={t`Організація`} breadcrumbs={breadcrumbs} />
                {details.isPending && <SkeletonPage />}
            </>
        );
    }

    const target = { ...organization, ownRoles: organization.storage.ownRoles };
    const open = organization.state === "Active" && organization.storage.isCurrent;
    return (
        <>
            <PageHeader
                title={organization.name}
                subtitle={
                    <span className={layout.cluster}>
                        {organization.shortName && <span>{organization.shortName}</span>}
                        <span className={layout.mono}>{organization.code}</span>
                        <OrganizationStateBadge state={organization.state} isCurrent={organization.storage.isCurrent} />
                    </span>
                }
                breadcrumbs={[...breadcrumbs, { text: organization.shortName ?? organization.name }]}
                actions={
                    <>
                        {open && (
                            <Button variant="secondary" iconEnd={ArrowUpRight} onClick={() => openInOrganization(organization.code, "/")}>
                                {t`Перейти в організацію`}
                            </Button>
                        )}
                        <OrganizationActionButtons organization={target} actions={actions} variant="secondary" size="md" />
                    </>
                }
            />

            <div className={layout.stackLg}>
                <StateNotice organization={organization} />
                <KeyFigures organization={organization} />
                <div className={layout.cols}>
                    <AdministratorsCard organization={organization} />
                    <Card title={t`Відомості`}>
                        <DescriptionList
                            items={[
                                [t`Повна назва`, organization.name],
                                [t`Скорочена назва`, organization.shortName ?? "—"],
                                [t`Код`, <span className={layout.mono}>{organization.code}</span>],
                                [t`Адреса`, <span className={layout.mono}>{`/o/${organization.code}`}</span>],
                                [t`Створено`, formatDateTime(organization.createdAt)],
                                [t`Змінено`, formatDateTime(organization.updatedAt)],
                                [t`Остання подія`, formatDateTime(organization.content?.lastActivityAt)],
                            ]}
                        />
                    </Card>
                    <Card title={t`База даних і файли`}>
                        <DescriptionList
                            items={[
                                [t`База даних`, <span className={layout.mono}>{organization.storage.databaseName}</span>],
                                [
                                    t`Розмір бази`,
                                    organization.storage.databaseSize === null ? "—" : formatFileSize(organization.storage.databaseSize),
                                ],
                                [
                                    t`Файли`,
                                    `${formatFileSize(organization.storage.fileSize)} · ${t`${formatNumber(organization.storage.fileCount)} шт.`}`,
                                ],
                                [t`Шифрування файлів`, t`AES-256-GCM, власний ключ організації`],
                                [
                                    t`Ролі PostgreSQL`,
                                    organization.storage.ownRoles ? t`Власні (власник і застосунок)` : t`Обліковий запис майстер-бази`,
                                ],
                                [
                                    t`Схема`,
                                    <span className={layout.stackSm}>
                                        <span className={layout.mono}>{organization.storage.schemaVersion ?? "—"}</span>
                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                            {organization.storage.isCurrent ? t`Актуальна` : t`Потребує оновлення`}
                                        </span>
                                    </span>,
                                ],
                                [t`Оновлено`, formatDateTime(organization.storage.migratedAt)],
                            ]}
                        />
                    </Card>
                </div>
                <PeopleCard organization={organization} />
                <div className={layout.split}>
                    <EventsCard organization={organization} />
                    {organization.content && <DocumentsCard organization={organization} />}
                </div>
            </div>

            {actions.dialog}
        </>
    );
}

/**
 * Props of the parts of the page.
 */
interface PartProps {
    /** The organization. */
    readonly organization: OrganizationDetails;
}

/**
 * Explains why some data is missing: a suspended organization, an outdated database or one that could not be read.
 * @param props The props.
 * @returns The notice, or nothing for an organization that works.
 */
function StateNotice({ organization }: PartProps) {
    const { t } = useLingui();
    if (organization.state === "Suspended") {
        return (
            <Alert tone="outline">
                {t`Організацію призупинено: вона не відповідає на запити, а її база закрита для застосунку. Люди показані з їхніх облікових записів, без посад; кількість документів, новин і подій з'явиться після відновлення.`}
            </Alert>
        );
    }

    if (organization.state === "Active" && !organization.storage.isCurrent) {
        return (
            <Alert tone="danger">
                {t`База організації не оновлена до поточної схеми, тому організація не відповідає на запити. Перезапустіть сервер або виконайте команду migrate (README, «Бази організацій: обслуговування»).`}
            </Alert>
        );
    }

    if (organization.state === "Active" && organization.content === null) {
        return <Alert tone="danger">{t`Не вдалося прочитати базу організації. Подробиці — у журналі сервера.`}</Alert>;
    }

    if (organization.state === "Creating" || organization.state === "Deleting") {
        return <Alert tone="outline">{t`Організація створюється або видаляється: сервер завершить це під час наступного запуску.`}</Alert>;
    }

    return null;
}

/**
 * The key figures: people, guests, activity and what the database holds, linked into the organization.
 * @param props The props.
 * @returns The cards.
 */
function KeyFigures({ organization }: PartProps) {
    const { t } = useLingui();
    const content = organization.content;
    const at = (path: string) =>
        organization.state === "Active" && organization.storage.isCurrent ? `/o/${organization.code}${path}` : undefined;
    return (
        <div className={layout.colsStats}>
            <StatCard
                icon={Users}
                label={t`Працівників`}
                value={formatNumber(organization.memberCount)}
                href={at("/admin/users")}
                inverse
            />
            <StatCard icon={UserCheck} label={t`Входили за 30 днів`} value={content ? formatNumber(content.activeLast30Days) : "—"} />
            <StatCard icon={UsersRound} label={t`Гостей з інших організацій`} value={formatNumber(organization.guestCount)} />
            <StatCard icon={UserRoundX} label={t`Не активували запис`} value={content ? formatNumber(content.awaitingActivation) : "—"} />
            <StatCard
                icon={FileText}
                label={t`Документів`}
                value={content ? formatNumber(content.documents) : "—"}
                href={at("/documents")}
            />
            <StatCard icon={Network} label={t`Підрозділів`} value={content ? formatNumber(content.units) : "—"} href={at("/structure")} />
            <StatCard icon={Newspaper} label={t`Новин`} value={content ? formatNumber(content.news) : "—"} href={at("/news")} />
            <StatCard icon={MessagesSquare} label={t`Чатів`} value={content ? formatNumber(content.chats) : "—"} />
        </div>
    );
}

/**
 * The people of the organization with their positions, searchable, a page at a time.
 * @param props The props.
 * @returns The card.
 */
function PeopleCard({ organization }: PartProps) {
    const { t } = useLingui();
    const { list, setFilter } = useListParams(10);
    const search = (list.search ?? "").trim().toLocaleLowerCase();
    const found = search
        ? organization.people.filter((person) =>
              [person.fullName, person.email, person.position ?? "", person.unit ?? ""].some((value) =>
                  value.toLocaleLowerCase().includes(search),
              ),
          )
        : organization.people;
    const shown = found.slice((list.page - 1) * list.pageSize, list.page * list.pageSize);
    const all = organization.state === "Active" && organization.storage.isCurrent;

    const columns: GridColumn<OrganizationPerson>[] = [
        {
            key: "name",
            title: t`Людина`,
            primary: true,
            render: (person) => <PersonName name={person.fullName} photoId={person.photoId} meta={person.email} />,
        },
        {
            key: "position",
            title: t`Посада`,
            render: (person) =>
                person.position ? (
                    <span className={layout.stackSm}>
                        <span>{person.position}</span>
                        {person.unit && <span className={[layout.textSm, layout.muted].join(" ")}>{person.unit}</span>}
                    </span>
                ) : (
                    "—"
                ),
        },
        { key: "status", title: t`Стан`, render: (person) => <PersonStatus person={person} /> },
        {
            key: "signIn",
            title: t`Останній вхід`,
            nowrap: true,
            render: (person) => (person.lastSignInAt ? formatAgo(person.lastSignInAt) : t`Входів не було`),
        },
    ];

    return (
        <Card
            title={t`Люди`}
            subtitle={
                organization.memberCount > organization.people.length
                    ? t`Показано ${formatNumber(organization.people.length)} з ${formatNumber(organization.memberCount)} за прізвищем.`
                    : t`Усі, хто обіймає посаду в організації.`
            }
            actions={
                all && (
                    <Button
                        variant="ghost"
                        size="sm"
                        iconEnd={ArrowUpRight}
                        onClick={() => openInOrganization(organization.code, "/admin/users")}
                    >
                        {t`Керувати користувачами`}
                    </Button>
                )
            }
        >
            <div className={layout.stack}>
                <div className={layout.row}>
                    <SearchInput
                        value={list.search ?? ""}
                        onSearch={(value) => setFilter("search", value)}
                        placeholder={t`Пошук за ім'ям, поштою або посадою`}
                    />
                </div>
                <DataGrid
                    columns={columns}
                    result={{ items: shown, page: list.page, pageSize: list.pageSize, totalCount: found.length }}
                    rowKey={(person) => person.id}
                    caption={t`Люди організації`}
                    emptyIcon={Users}
                    emptyTitle={search ? t`Нікого не знайдено` : t`Людей ще немає`}
                    emptyText={search ? t`Змініть запит.` : t`Додайте працівників на сторінці користувачів організації.`}
                />
            </div>
        </Card>
    );
}

/**
 * Whether a person's account works, waits for its activation or is blocked.
 * @param props The props.
 * @param props.person The person.
 * @returns The badge.
 */
function PersonStatus({ person }: { readonly person: OrganizationPerson }) {
    const { t } = useLingui();
    if (!person.isActive) {
        return <Badge tone="danger">{t`Заблоковано`}</Badge>;
    }

    if (person.awaitsActivation) {
        return <Badge tone="dashed">{t`Очікує активації`}</Badge>;
    }

    return <Badge tone="outline">{t`Активний`}</Badge>;
}

/**
 * The people who manage the users of the organization.
 * @param props The props.
 * @returns The card.
 */
function AdministratorsCard({ organization }: PartProps) {
    const { t } = useLingui();
    return (
        <Card
            title={t`Адміністратори`}
            subtitle={t`Керують користувачами організації: роль адміністратора або дозвіл «Керування користувачами».`}
        >
            {organization.administrators.length === 0 ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {organization.content
                        ? t`В організації немає власного адміністратора: нею керують адміністратори платформи.`
                        : t`Список з'явиться, коли база організації буде доступна.`}
                </p>
            ) : (
                <List>
                    {organization.administrators.map((person) => (
                        <ListItem
                            key={person.id}
                            start={<Avatar name={person.fullName} photoId={person.photoId} size="sm" decorative />}
                            title={person.fullName}
                            meta={[[person.position, person.unit].filter(Boolean).join(", "), person.email].filter(Boolean).join(" · ")}
                        />
                    ))}
                </List>
            )}
        </Card>
    );
}

/**
 * The documents of the organization by state.
 * @param props The props.
 * @returns The card.
 */
function DocumentsCard({ organization }: PartProps) {
    const { t, i18n } = useLingui();
    const byStatus = organization.content?.documentsByStatus ?? {};
    return (
        <Card title={t`Документи за станом`}>
            <DescriptionList
                items={documentStates.map(
                    (state) =>
                        [
                            i18n._(documentStatusNames[state]),
                            formatNumber(Object.hasOwn(byStatus, state) ? (byStatus[state] ?? 0) : 0),
                        ] as const,
                )}
            />
        </Card>
    );
}

/**
 * The latest entries of the organization's audit trail.
 * @param props The props.
 * @returns The card.
 */
function EventsCard({ organization }: PartProps) {
    const { t } = useLingui();
    return (
        <Card
            title={t`Останні події`}
            subtitle={t`Записи журналу аудиту організації.`}
            actions={
                organization.content && (
                    <ButtonLink to="/admin/audit" variant="ghost" size="sm" iconEnd={History}>
                        {t`Увесь журнал`}
                    </ButtonLink>
                )
            }
        >
            {organization.recentEvents.length === 0 ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {organization.content ? t`Подій ще немає.` : t`Події з'являться, коли база організації буде доступна.`}
                </p>
            ) : (
                <List>
                    {organization.recentEvents.map((event) => {
                        const name = Object.hasOwn(auditActionNames, event.action) ? auditActionNames[event.action] : undefined;
                        return (
                            <ListItem
                                key={event.id}
                                start={<Avatar name={event.userName ?? t`Система`} photoId={event.userPhotoId} size="sm" decorative />}
                                title={name ? t(name) : event.action}
                                meta={[event.userName, event.details].filter(Boolean).join(" · ")}
                                end={
                                    <span className={[layout.textSm, layout.muted].join(" ")} title={formatDateTime(event.occurredAt)}>
                                        {formatDate(event.occurredAt)}
                                    </span>
                                }
                            />
                        );
                    })}
                </List>
            )}
        </Card>
    );
}
