import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Building2, Copy, FilePlus, Plus, Route, Search, Trash2, UserRound, Users } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import type { SavedRouteDto } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import { formatNumber } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
import { EmptyState } from "@/shared/ui/EmptyState";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { toast } from "@/shared/ui/Toast";
import { refreshSavedRoutes, savedRoutesApi, savedRoutesQuery } from "@/features/documents/api/documentsApi";
import { findRoutes, peopleOf } from "@/features/documents/lib/savedRoutes";
import styles from "./savedRoutes.module.css";

/**
 * The saved routes: the base ones the organization offers to everyone and the person's own, a tab each; every row names
 * the people of its route, and a document starts from it with one press. The page's one button creates a route of the
 * tab in sight. Where there are only one's own routes and nothing else to keep, there are no tabs.
 * @returns The page.
 */
export function SavedRoutesPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const routes = useQuery(savedRoutesQuery);
    const search = params.get("search") ?? "";
    const canManage = hasPermission(useCurrentUser(), Permissions.documentsRoutes);
    const all = routes.data ?? [];
    const found = findRoutes(all, search);
    // Whoever keeps the base routes sees their place even while it is empty.
    const tabbed = canManage || all.some((route) => route.isShared);
    const base = tabbed && params.get("scope") !== "own";
    const kind = all.filter((route) => route.isShared === base);
    const shown = found.filter((route) => route.isShared === base);
    const others = found.length - shown.length;
    const none = routes.data !== undefined && kind.length === 0;

    /**
     * Searches from the first page.
     * @param term What was typed; an empty text shows every route.
     */
    function find(term: string): void {
        const next = new URLSearchParams(params);
        next.delete("page");
        if (term) {
            next.set("search", term);
        } else {
            next.delete("search");
        }

        setParams(next, { replace: true });
    }

    const columns: ListColumn<SavedRouteDto>[] = [
        {
            key: "name",
            title: t`Назва`,
            primary: true,
            sortValue: (route) => route.name,
            // A route the person may change opens; one of the organization they may only use has no page of its own.
            render: (route) =>
                route.canEdit ? (
                    <GridPrimary to={`/documents/routes/${route.id}/edit`}>{route.name}</GridPrimary>
                ) : (
                    <strong>{route.name}</strong>
                ),
        },
        {
            key: "route",
            title: t`Маршрут`,
            width: 36,
            // By the people in the order of the route: those that begin with the same person stand together.
            sortValue: (route) =>
                peopleOf(route)
                    .map((person) => person.fullName ?? "")
                    .join(", "),
            render: (route) => <RouteText route={route} />,
        },
        {
            key: "participants",
            title: t`Учасників`,
            end: true,
            sortValue: (route) => peopleOf(route).length,
            render: (route) => formatNumber(peopleOf(route).length),
        },
        {
            key: "stages",
            title: t`Етапів`,
            end: true,
            sortValue: (route) => route.stages.length,
            render: (route) => formatNumber(route.stages.length),
        },
        { key: "actions", title: t`Дії`, actions: true, render: (route) => <RouteActions route={route} /> },
    ];

    /**
     * The address of a tab, with the same search.
     * @param scope The tab.
     * @returns The address.
     */
    function tabOf(scope: "base" | "own"): string {
        return `/documents/routes?${new URLSearchParams(search ? { scope, search } : { scope })}`;
    }

    const create =
        base && canManage ? (
            <ButtonLink to="/documents/routes/new?scope=base" icon={Plus}>
                {t`Новий базовий маршрут`}
            </ButtonLink>
        ) : (
            <ButtonLink to="/documents/routes/new" icon={Plus}>
                {t`Новий маршрут`}
            </ButtonLink>
        );

    return (
        <>
            <PageHeader
                title={t`Збережені маршрути`}
                subtitle={t`Люди, яких Ви додаєте до документів разом. Оберіть маршрут — і документ одразу матиме всі його етапи.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Збережені маршрути` }]}
                actions={
                    <>
                        {canManage && (
                            <ButtonLink to="/documents/groups" variant="secondary" icon={Users}>
                                {t`Групи`}
                            </ButtonLink>
                        )}
                        {!none && create}
                    </>
                }
            />

            {routes.isPending && <SkeletonTable columns={5} />}

            {routes.data && tabbed && (
                <Tabs label={t`Чиї маршрути`}>
                    <Tab to={tabOf("base")} active={base} icon={Building2}>
                        {t`Базові (${found.filter((route) => route.isShared).length})`}
                    </Tab>
                    <Tab to={tabOf("own")} active={!base} icon={UserRound}>
                        {t`Мої (${found.filter((route) => !route.isShared).length})`}
                    </Tab>
                </Tabs>
            )}

            {routes.data && (
                <div className={layout.stack}>
                    {tabbed && !none && (
                        <p className={layout.muted}>
                            {!base
                                ? t`Ці маршрути бачите лише Ви.`
                                : canManage
                                  ? t`Кабінет пропонує ці маршрути в новому документі всім, хто створює документи в організації.`
                                  : t`Ці маршрути пропонує організація. Щоб змінити маршрут під себе, створіть його копію.`}
                        </p>
                    )}
                    {none ? (
                        <Card>
                            <EmptyState
                                icon={Route}
                                title={base ? t`Базових маршрутів ще немає` : t`Збережених маршрутів ще немає`}
                                text={
                                    base
                                        ? t`Додайте ті, якими в організації користуються найчастіше: працівникам не доведеться щоразу шукати учасників.`
                                        : t`Створіть маршрут тут або збережіть його просто з документа, коли додасте учасників.`
                                }
                            >
                                {create}
                            </EmptyState>
                        </Card>
                    ) : (
                        // One block of the stack: the bar keeps its own distance from the list.
                        <div>
                            <FilterBar
                                search={<SearchInput compact value={search} placeholder={t`Назва або прізвище`} onSearch={find} />}
                                filtered={search !== ""}
                                found={shown.length}
                                onReset={() => find("")}
                            />
                            <DataGrid
                                columns={columns}
                                rows={shown}
                                rowKey={(route) => route.id}
                                caption={t`Збережені маршрути`}
                                emptyIcon={Search}
                                emptyTitle={t`Маршрутів не знайдено`}
                                emptyText={others > 0 ? t`Змініть пошук або перегляньте іншу вкладку: там є збіги.` : t`Змініть пошук.`}
                                emptyAction={<ResetFilters onReset={() => find("")} />}
                            />
                        </div>
                    )}
                </div>
            )}
        </>
    );
}

/**
 * A saved route in one line: the people with their roles, an arrow between the stages; those of one stage, who act in any
 * order, stand with a comma.
 * @param props The props.
 * @param props.route The route.
 * @returns The text.
 */
function RouteText({ route }: { readonly route: SavedRouteDto }) {
    const { t } = useLingui();
    const missing = t`не може взяти участь`;
    const unknown = t`Недоступний`;
    return route.stages
        .map((stage) =>
            stage.participants
                .map((person) => {
                    const role = t(participantRoleNames[person.role]).toLocaleLowerCase();
                    return `${person.fullName ?? unknown} (${person.canTakePart ? role : `${role}, ${missing}`})`;
                })
                .join(", "),
        )
        .join(" → ");
}

/**
 * What to do with a saved route.
 * @param props The props.
 * @param props.route The route.
 * @returns The buttons.
 */
function RouteActions({ route }: { readonly route: SavedRouteDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const remove = useMutation({
        mutationFn: () => savedRoutesApi.remove(route.id),
        onSuccess: async () => {
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus();
            await refreshSavedRoutes(queryClient);
            toast(t`Маршрут видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити маршрут. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Deletes the route after a question.
     */
    async function askToRemove(): Promise<void> {
        const name = insideQuotes(route.name);
        const confirmed = await confirm({
            title: route.isShared ? t`Видалити базовий маршрут?` : t`Видалити маршрут?`,
            text: route.isShared
                ? t`Маршрут «${name}» зникне для всіх в організації. Уже створені документи не зміняться.`
                : t`Маршрут «${name}» буде видалено. Уже створені документи не зміняться.`,
            confirmText: t`Видалити маршрут`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <div className={styles.tools}>
            <ButtonLink to={`/documents/new?route=${route.id}`} variant="secondary" size="sm" icon={FilePlus}>
                {t`Створити документ`}
            </ButtonLink>
            <ButtonLink to={`/documents/routes/new?copy=${route.id}`} variant="ghost" size="sm" icon={Copy} iconOnly>
                {t`Створити копію`}
            </ButtonLink>
            {route.canEdit && (
                <Button variant="ghost" size="sm" icon={Trash2} iconOnly busy={remove.isPending} onClick={() => void askToRemove()}>
                    {t`Видалити`}
                </Button>
            )}
        </div>
    );
}
