import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Eye, Newspaper, Pencil } from "lucide-react";
import { useEffect } from "react";
import { useParams } from "react-router";
import { isGone, isRefusal } from "@/shared/api/loadErrors";
import { formatDate } from "@/shared/i18n/format";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { articleQuery, newsApi } from "@/features/news/api/newsApi";
import { ArticleBody } from "@/features/news/components/ArticleBody";
import { Discussion } from "@/features/news/components/Discussion";
import styles from "./news.module.css";

/**
 * An article: cover, lead, text with its images and galleries, reactions and the discussion.
 * @returns The page.
 */
export function ArticlePage() {
    const { t } = useLingui();
    const { slug = "" } = useParams();
    // An article that was deleted or unpublished is the page's own state; other failures are a toast.
    const article = useQuery({ ...articleQuery(slug), meta: { loadErrors: "refusal-is-content" } });
    const queryClient = useQueryClient();
    const published = article.data?.publishedAt ? article.data.id : undefined;

    // The reader counts once; a view that was not recorded is nothing to tell them.
    useEffect(() => {
        if (published === undefined) {
            return;
        }

        newsApi.recordView(published).then(
            (viewCount) => {
                queryClient.setQueryData(articleQuery(slug).queryKey, (known) => known && { ...known, viewCount });
            },
            () => undefined,
        );
    }, [published, slug, queryClient]);

    if (article.isPending) {
        return <SkeletonPage variant="article" />;
    }

    // A reload that failed keeps the article already shown; only one that is gone leaves the page.
    if (article.data === undefined || isGone(article.error)) {
        return (
            <>
                <PageHeader
                    title={isRefusal(article.error) ? t`Новину не знайдено` : t`Новина`}
                    breadcrumbs={[{ text: t`Новини`, to: "/news" }, { text: t`Новина` }]}
                />
                {isRefusal(article.error) && (
                    <Card>
                        <EmptyState
                            icon={Newspaper}
                            title={t`Новину не знайдено`}
                            text={t`Можливо, її було видалено або знято з публікації.`}
                        >
                            <ButtonLink to="/news" icon={ArrowLeft}>
                                {t`До новин`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    const data = article.data;
    return (
        <article className={styles.article}>
            <PageHeader
                title={data.title}
                breadcrumbs={[
                    { text: t`Новини`, to: "/news" },
                    { text: data.category.name, to: `/news?category=${data.category.code}` },
                ]}
                actions={
                    data.canManage && (
                        <ButtonLink to={`/news/manage/${data.id}`} variant="secondary" icon={Pencil}>
                            {t`Редагувати`}
                        </ButtonLink>
                    )
                }
            >
                <div className={styles.meta}>
                    {!data.publishedAt && <Badge tone="dashed">{t`Чернетка`}</Badge>}
                    <span>{formatDate(data.publishedAt ?? data.updatedAt)}</span>
                    <span title={t`Переглядів`}>
                        · <Icon icon={Eye} size="sm" />
                        {data.viewCount}
                    </span>
                </div>
            </PageHeader>
            {data.coverImageUrl && <img className={styles.articleCover} src={data.coverImageUrl} alt="" fetchPriority="high" />}
            <PersonName name={data.author.fullName} photoId={data.author.photoId} meta={t`Автор новини`} size="md" />
            <p className={styles.lead}>{data.summary}</p>
            <ArticleBody html={data.bodyHtml} />
            <hr className={styles.divider} />
            {/* Of its own for every article: a comment begun under one must not go under the next. */}
            <Discussion key={data.id} articleId={data.id} />
            <ButtonLink to="/news" variant="ghost" icon={ArrowLeft}>
                {t`Усі новини`}
            </ButtonLink>
        </article>
    );
}
