import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Check, Newspaper, Pin, Plus } from "lucide-react";
import type { NewsListItemDto } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { useListParams } from "@/shared/lib/listParams";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { newsListQuery } from "@/features/news/api/newsApi";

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
 * The drafts and the published articles of the cabinet.
 * @returns The page.
 */
export function NewsManagePage() {
    const { t } = useLingui();
    const { list, setFilter, filtered, reset } = useListParams();
    const result = useQuery(newsListQuery({ ...list, includeDrafts: true }));

    const columns: GridColumn<NewsListItemDto>[] = [
        {
            key: "title",
            title: t`Заголовок`,
            sortKey: "title",
            primary: true,
            render: (item) => (
                <GridPrimary to={`/news/manage/${item.id}`} secondary={item.category.name}>
                    {item.title}
                </GridPrimary>
            ),
        },
        {
            key: "status",
            title: t`Статус`,
            sortKey: "status",
            render: (item) => (
                <>
                    {item.publishedAt ? (
                        <Badge tone="inverse" icon={Check}>
                            {t`Опубліковано`}
                        </Badge>
                    ) : (
                        <Badge tone="dashed">{t`Чернетка`}</Badge>
                    )}{" "}
                    {item.isPinned && <Badge icon={Pin}>{t`Закріплено`}</Badge>}
                </>
            ),
        },
        {
            key: "published",
            title: t`Опубліковано`,
            sortKey: "published",
            render: (item) => <Day moment={item.publishedAt} />,
        },
        { key: "updated", title: t`Змінено`, sortKey: "updated", render: (item) => <Day moment={item.updatedAt} /> },
        {
            key: "author",
            title: t`Автор`,
            sortKey: "author",
            render: (item) => <PersonName name={item.authorName} photoId={item.authorPhotoId} />,
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Керування новинами`}
                subtitle={t`Чернетки й опубліковані новини. Опубліковані бачать усі користувачі кабінету.`}
                breadcrumbs={[{ text: t`Новини`, to: "/news" }, { text: t`Керування` }]}
                actions={
                    <ButtonLink to="/news/manage/new" icon={Plus}>
                        {t`Створити новину`}
                    </ButtonLink>
                }
                width="wide"
            />
            <FilterBar
                search={
                    <SearchInput
                        compact
                        value={list.search ?? ""}
                        placeholder={t`Заголовок або анонс`}
                        onSearch={(value) => setFilter("search", value)}
                    />
                }
                filtered={filtered}
                found={result.data?.totalCount}
                onReset={reset}
            />
            {result.isPending && <SkeletonTable rows={8} columns={3} />}
            {result.data && (
                <DataGrid
                    columns={columns}
                    result={result.data}
                    rowKey={(item) => item.id}
                    caption={t`Новини`}
                    emptyIcon={Newspaper}
                    emptyTitle={filtered ? t`Новин не знайдено` : t`Новин ще немає`}
                    emptyAction={
                        filtered ? (
                            <ResetFilters onReset={reset} />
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
