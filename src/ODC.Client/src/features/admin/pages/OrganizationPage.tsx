import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import {
    ArrowUpRight,
    Building2,
    FileSignature,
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
import type { DocumentStatus, OrganizationDetailsDto, OrganizationPersonDto } from "@/shared/api/schema";
import { auditActionNames, documentStatusNames, organizationCreationStepNames } from "@/shared/i18n/display";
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
import { organizationQuery } from "@/features/admin/api/adminApi";
import { useListParams } from "@/features/admin/hooks/useListParams";
import styles from "./OrganizationPage.module.css";
import { OrganizationActionButtons, useOrganizationActions } from "@/features/admin/components/OrganizationActions";
import { OrganizationStateBadge } from "@/features/admin/components/OrganizationStateBadge";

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
    const { code = "" } = useParams();
    const navigate = useNavigate();
    const details = useQuery(organizationQuery(code));
    const actions = useOrganizationActions(() => navigate("/admin/organizations", { replace: true }));
    const breadcrumbs = [
        { text: t`Адміністрування`, to: "/admin" },
        { text: t`Організації`, to: "/admin/organizations" },
    ];

    if (isRefusal(details.error) && details.data?.state === "Creating") {
        // It was being created and is gone: the background work failed and removed what it had begun.
        return (
            <>
                <PageHeader title={details.data.name} breadcrumbs={breadcrumbs} />
                <EmptyState
                    icon={Building2}
                    title={t`Не вдалося створити організацію`}
                    text={t`Сервер прибрав усе, що встиг створити. Причина — у журналі аудиту («Невдале створення організації») та в журналі сервера; спробуйте створити її ще раз.`}
                >
                    <ButtonLink to="/admin/organizations" variant="secondary">
                        {t`До організацій`}
                    </ButtonLink>
                </EmptyState>
            </>
        );
    }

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
                        <span>{organization.code}</span>
                        <OrganizationStateBadge
                            state={organization.state}
                            isCurrent={organization.storage.isCurrent}
                            step={organization.creationStep}
                        />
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
                <div className={[styles.pair, styles.even].join(" ")}>
                    <AdministratorsCard organization={organization} />
                    <Card title={t`Відомості`}>
                        <DescriptionList
                            items={[
                                [t`Повна назва`, organization.name],
                                [t`Скорочена назва`, organization.shortName ?? "—"],
                                [t`Код`, organization.code],
                                [t`Адреса`, `/o/${organization.code}`],
                                [t`Створено`, formatDateTime(organization.createdAt)],
                                [t`Змінено`, formatDateTime(organization.updatedAt)],
                                [t`Остання подія`, formatDateTime(organization.content?.lastActivityAt)],
                            ]}
                        />
                    </Card>
                </div>
                <StorageCard organization={organization} />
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
 * The name and the moment of a migration from its identifier ("20261111213522_InitialCreate").
 * @param version The identifier of the last migration.
 * @returns The name and the moment (yyyy-MM-ddTHH:mm:ssZ), or null for something else.
 */
export function migrationOf(version: string | null): { readonly name: string; readonly at: string } | null {
    const match = /^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})_(.+)$/.exec(version ?? "");
    if (!match) {
        return null;
    }

    const [, year, month, day, hour, minute, second, name = ""] = match;
    return { name, at: `${year}-${month}-${day}T${hour}:${minute}:${second}Z` };
}

/**
 * Props of the parts of the page.
 */
interface PartProps {
    /** The organization. */
    readonly organization: OrganizationDetailsDto;
}

/**
 * Explains why some data is missing: a suspended organization, an outdated database, one that could not be read or a
 * deletion under way (with the failure of its last attempt).
 * @param props The props.
 * @returns The notice, or nothing for an organization that works.
 */
function StateNotice({ organization }: PartProps) {
    const { t, i18n } = useLingui();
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
                {t`База організації не оновлена до поточної схеми, тому організація не відповідає на запити. Перезапустіть сервер або виконайте команду migrate (docs/ORGANIZATION-DATABASES.md).`}
            </Alert>
        );
    }

    if (organization.state === "Active" && organization.content === null) {
        return <Alert tone="danger">{t`Не вдалося прочитати базу організації. Подробиці — у журналі сервера.`}</Alert>;
    }

    if (organization.state === "Creating") {
        const step = i18n._(organizationCreationStepNames[organization.creationStep ?? "Queued"]);
        return (
            <Alert tone="outline">
                {t`Організація створюється у фоні (крок: ${step}). Сторінка оновиться сама, щойно організація запрацює.`}
            </Alert>
        );
    }

    if (organization.state === "Deleting") {
        return organization.deletionFailedAt ? (
            <Alert tone="danger">
                {t`Організація видаляється, але остання спроба (${formatDateTime(organization.deletionFailedAt)}) не вдалася: ${organization.deletionError ?? "—"}. Сервер повторює спроби сам, щоразу з довшою паузою, щонайбільше годину; подробиці — у журналі сервера.`}
            </Alert>
        ) : (
            <Alert tone="outline">{t`Організація видаляється: сервер завершує це у фоні. Сторінка оновиться сама.`}</Alert>
        );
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
            <StatCard icon={FileText} label={t`Документів`} value={content ? formatNumber(content.documents) : "—"} />
            <StatCard icon={Network} label={t`Підрозділів`} value={content ? formatNumber(content.units) : "—"} href={at("/structure")} />
            <StatCard icon={Newspaper} label={t`Новин`} value={content ? formatNumber(content.news) : "—"} href={at("/news")} />
            <StatCard icon={MessagesSquare} label={t`Чатів`} value={content ? formatNumber(content.chats) : "—"} />
            <StatCard icon={FileSignature} label={t`Підписаних файлів`} value={content ? formatNumber(content.signedFiles) : "—"} />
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

    const columns: GridColumn<OrganizationPersonDto>[] = [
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
function PersonStatus({ person }: { readonly person: OrganizationPersonDto }) {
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
            subtitle={t`Журнал аудиту організації та записи журналу платформи про неї.`}
            actions={
                <ButtonLink to={`/admin/audit?trail=${organization.code}`} variant="ghost" size="sm" iconEnd={History}>
                    {t`Увесь журнал`}
                </ButtonLink>
            }
        >
            {organization.recentEvents.length === 0 ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>{t`Подій ще немає.`}</p>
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

/**
 * The database and the files of the organization, across the page in two halves.
 * @param props The props.
 * @returns The card.
 */
function StorageCard({ organization }: PartProps) {
    const { t } = useLingui();
    const storage = organization.storage;
    const migration = migrationOf(storage.schemaVersion);
    return (
        <Card title={t`База даних і файли`}>
            <div className={styles.pair}>
                <DescriptionList
                    items={[
                        [t`База даних`, storage.databaseName],
                        [t`Розмір бази`, storage.databaseSize === null ? "—" : formatFileSize(storage.databaseSize)],
                        [t`Ролі PostgreSQL`, storage.ownRoles ? t`Власні (власник і застосунок)` : t`Обліковий запис майстер-бази`],
                        [
                            t`Схема`,
                            <span className={layout.stackSm}>
                                <span>{migration ? migration.name : (storage.schemaVersion ?? "—")}</span>
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {migration && `${t`міграція від ${formatDate(migration.at)}`} · `}
                                    {storage.isCurrent ? t`актуальна` : t`потребує оновлення`}
                                </span>
                            </span>,
                        ],
                    ]}
                />
                <DescriptionList
                    items={[
                        [
                            t`Файли`,
                            <>
                                {formatFileSize(storage.fileSize)} ·{" "}
                                <Plural value={storage.fileCount} one="# файл" few="# файли" many="# файлів" other="# файлу" />
                            </>,
                        ],
                        [t`Шифрування файлів`, t`AES-256-GCM, власний ключ організації`],
                        [t`Базу оновлено`, formatDateTime(storage.migratedAt)],
                    ]}
                />
            </div>
        </Card>
    );
}
