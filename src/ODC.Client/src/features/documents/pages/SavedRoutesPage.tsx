import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Copy, FilePlus, Pencil, Plus, Route, Search, Trash2, Users, X } from "lucide-react";
import { describeError } from "@/shared/api/problem";
import type { SavedRouteDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Pagination } from "@/shared/ui/Pagination";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { refreshSavedRoutes, savedRoutesApi, savedRoutesQuery } from "@/features/documents/api/documentsApi";
import { RouteStops, RouteSummary } from "@/features/documents/components/RouteLine";
import { findRoutes } from "@/features/documents/lib/savedRoutes";
import styles from "./savedRoutes.module.css";

/**
 * The saved routes: every one drawn as a line with its people, from which a document starts with one press.
 * @returns The page.
 */
export function SavedRoutesPage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const routes = useQuery(savedRoutesQuery);
    const search = params.get("search") ?? "";
    const found = pageOf(findRoutes(routes.data ?? [], search), Number(params.get("page")), pageSizeOf(params));
    const none = routes.data?.length === 0;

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

    const create = (
        <ButtonLink to="/documents/routes/new" icon={Plus}>
            {t`Новий маршрут`}
        </ButtonLink>
    );

    return (
        <>
            <PageHeader
                title={t`Збережені маршрути`}
                subtitle={t`Підписанти, яких Ви додаєте до документів разом. Оберіть маршрут — і документ одразу матиме їх усіх.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Збережені маршрути` }]}
                actions={!none && create}
            />

            {routes.isPending && <SkeletonList rows={3} framed />}

            {none && (
                <Card>
                    <EmptyState
                        icon={Route}
                        title={t`Збережених маршрутів ще немає`}
                        text={t`Створіть маршрут тут або збережіть його просто з документа, коли додасте підписантів.`}
                    >
                        {create}
                    </EmptyState>
                </Card>
            )}

            {routes.data && !none && (
                <div className={layout.stack}>
                    <div className={layout.row}>
                        <SearchInput value={search} placeholder={t`Назва маршруту або прізвище підписанта`} onSearch={find} />
                    </div>
                    {found.totalCount === 0 ? (
                        <Card>
                            <EmptyState icon={Search} title={t`Маршрутів не знайдено`} text={t`Змініть пошук.`}>
                                <Button variant="secondary" icon={X} onClick={() => find("")}>
                                    {t`Очистити пошук`}
                                </Button>
                            </EmptyState>
                        </Card>
                    ) : (
                        <ul className={styles.routes}>
                            {found.items.map((route) => (
                                <li key={route.id}>
                                    <RouteCard route={route} />
                                </li>
                            ))}
                        </ul>
                    )}
                    <Pagination page={found.page} pageSize={found.pageSize} totalCount={found.totalCount} />
                </div>
            )}
        </>
    );
}

/**
 * One saved route: its name, its line and what to do with it.
 * @param props The props.
 * @param props.route The route.
 * @returns The card.
 */
function RouteCard({ route }: { readonly route: SavedRouteDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const remove = useMutation({
        mutationFn: () => savedRoutesApi.remove(route.id),
        onSuccess: async () => {
            // The pressed button goes with its card.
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
            title: route.isShared ? t`Видалити спільний маршрут?` : t`Видалити маршрут?`,
            text: route.isShared
                ? t`Маршрут «${name}» зникне для всієї організації. Уже створені документи не зміняться.`
                : t`Маршрут «${name}» буде видалено. Уже створені документи не зміняться.`,
            confirmText: t`Видалити маршрут`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <Card>
            <div className={styles.route}>
                <div className={styles.head}>
                    <h2 className={styles.name}>{route.name}</h2>
                    <p className={styles.about}>
                        <span>
                            <RouteSummary route={route} />
                        </span>
                        {route.isShared && <Badge icon={Users}>{t`Спільний`}</Badge>}
                    </p>
                </div>
                <div className={styles.line}>
                    <RouteStops signers={route.signers} mode={route.signingMode} />
                </div>
                <div className={styles.tools}>
                    <ButtonLink to={`/documents/new?route=${route.id}`} variant="secondary" size="sm" icon={FilePlus}>
                        {t`Створити документ`}
                    </ButtonLink>
                    {route.canEdit && (
                        <ButtonLink to={`/documents/routes/${route.id}/edit`} variant="ghost" size="sm" icon={Pencil} iconOnly>
                            {t`Редагувати`}
                        </ButtonLink>
                    )}
                    <ButtonLink to={`/documents/routes/new?copy=${route.id}`} variant="ghost" size="sm" icon={Copy} iconOnly>
                        {t`Створити копію`}
                    </ButtonLink>
                    {route.canEdit && (
                        <Button variant="ghost" size="sm" icon={Trash2} iconOnly busy={remove.isPending} onClick={() => void askToRemove()}>
                            {t`Видалити`}
                        </Button>
                    )}
                </div>
            </div>
        </Card>
    );
}
