import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Check, Newspaper, Pin, Plus, X } from "lucide-react";
import type { NewsListItemDto } from "@/shared/api/schema";
import { newsCategoryNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { newsListQuery } from "@/features/news/api/newsApi";
import styles from "./news.module.css";

/**
 * A day, with the time in the tooltip: two moments in full would take the room of the titles.
 * @param props The props.
 * @param props.moment The moment, or null when it has not come.
 * @returns The day.
 */
function Day({ moment }: { readonly moment: string | null }) {
    return <span title={moment ? formatDateTime(moment) : undefined}>{formatDay(moment)}</span>;
}

/**
 * Drafts and published articles of the organizations whose news the user manages.
 * @returns The page.
 */
export function NewsManagePage() {
    const { t } = useLingui();
    const [params, setParams] = useViewParams();
    const search = params.get("search") ?? undefined;
    const result = useQuery(
        newsListQuery({
            search,
            includeDrafts: true,
            page: Math.max(1, Number(params.get("page")) || 1),
            pageSize: pageSizeOf(params),
            sortBy: params.get("sortBy") ?? undefined,
            descending: params.get("descending") === "true",
        }),
    );

    const columns: GridColumn<NewsListItemDto>[] = [
        {
            key: "title",
            title: t`Заголовок`,
            sortKey: "title",
            primary: true,
            render: (item) => (
                <GridPrimary
                    to={`/news/manage/${item.id}`}
                    secondary={`${t(newsCategoryNames[item.category])} · ${item.organization?.name ?? t`Увесь кабінет`}`}
                >
                    {item.title}
                </GridPrimary>
            ),
        },
        {
            key: "status",
            title: t`Статус`,
            render: (item) => (
                <div className={layout.cluster}>
                    {item.publishedAt ? (
                        <Badge tone="inverse" icon={Check}>
                            {t`Опубліковано`}
                        </Badge>
                    ) : (
                        <Badge tone="dashed">{t`Чернетка`}</Badge>
                    )}
                    {item.isPinned && <Badge icon={Pin}>{t`Закріплено`}</Badge>}
                </div>
            ),
        },
        { key: "published", title: t`Опубліковано`, nowrap: true, render: (item) => <Day moment={item.publishedAt} /> },
        { key: "updated", title: t`Змінено`, sortKey: "updated", nowrap: true, render: (item) => <Day moment={item.updatedAt} /> },
        { key: "author", title: t`Автор`, render: (item) => <PersonName name={item.authorName} photoId={item.authorPhotoId} /> },
    ];

    /**
     * Shows the articles a search finds, from the first page.
     * @param value The search; empty shows every article again.
     */
    function searchFor(value: string): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set("search", value);
        } else {
            next.delete("search");
        }

        next.delete("page");
        setParams(next, { replace: true });
    }

    return (
        <>
            <PageHeader
                title={t`Керування новинами`}
                subtitle={t`Чернетки та опубліковані матеріали організацій, новинами яких Ви керуєте.`}
                breadcrumbs={[{ text: t`Новини`, to: "/news" }, { text: t`Керування` }]}
                actions={
                    <ButtonLink to="/news/manage/new" icon={Plus}>
                        {t`Створити новину`}
                    </ButtonLink>
                }
            />
            <div className={styles.toolbar}>
                <SearchInput value={search ?? ""} placeholder={t`Заголовок або анонс`} onSearch={searchFor} />
            </div>
            {result.isPending && <SkeletonTable rows={8} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Новини`}
                    emptyIcon={Newspaper}
                    emptyTitle={search ? t`Новин не знайдено` : t`Новин ще немає`}
                    emptyAction={
                        search ? (
                            <Button variant="secondary" icon={X} onClick={() => searchFor("")}>
                                {t`Скинути фільтри`}
                            </Button>
                        ) : (
                            <ButtonLink to="/news/manage/new" variant="secondary" icon={Plus}>
                                {t`Створити новину`}
                            </ButtonLink>
                        )
                    }
                />
            )}
        </>
    );
}
