import { useLingui } from "@lingui/react/macro";
import { queryOptions, useQuery } from "@tanstack/react-query";
import {
    ArrowRight,
    BadgeCheck,
    ChevronRight,
    CircleCheck,
    FilePlus,
    FileSignature,
    Hourglass,
    Newspaper,
    Pencil,
    Pin,
    Signature,
} from "lucide-react";
import { api } from "@/shared/api/client";
import { isElsewhere, linkTo } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import { documentKindNames, newsCategoryNames } from "@/shared/i18n/display";
import { formatDate, formatNumber, kyivHour } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser, useOrganization, useOrganizationNames } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { SkeletonCards, SkeletonPage } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import styles from "./HomePage.module.css";

/**
 * The home page data.
 */
const dashboardQuery = queryOptions({
    queryKey: ["dashboard"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/dashboard", { signal })),
});

/**
 * The home page: greeting, key figures, documents awaiting the user's signature and the latest news.
 * @returns The page.
 */
export function HomePage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const organization = useOrganization();
    const nameOf = useOrganizationNames();
    const summary = useQuery(dashboardQuery);
    const canDocuments = hasPermission(user, Permissions.documentsView);
    const canNews = hasPermission(user, Permissions.newsView);
    const parts = user.fullName.split(" ").filter(Boolean);
    const firstName = parts.length > 1 ? parts[1] : user.fullName;
    const hour = kyivHour(new Date());
    const greeting = hour < 5 ? t`Доброго вечора,` : hour < 12 ? t`Доброго ранку,` : hour < 18 ? t`Доброго дня,` : t`Доброго вечора,`;

    return (
        <div className={layout.stackXl}>
            <DocumentTitle>{t`Головна`}</DocumentTitle>
            <section className={styles.hero} data-inverse>
                <p className={[layout.textSm, layout.strong].join(" ")}>{greeting}</p>
                <h1 tabIndex={-1}>{firstName}</h1>
                <p
                    className={styles.lead}
                >{t`Документи, що очікують Вашого підпису, новини організації та швидкий доступ до сервісів — в одному місці.`}</p>
                <div className={layout.cluster}>
                    {hasPermission(user, Permissions.documentsCreate) && (
                        <ButtonLink to="/documents/new" icon={FilePlus}>
                            {t`Новий документ`}
                        </ButtonLink>
                    )}
                    {hasPermission(user, Permissions.signingUse) && (
                        <ButtonLink to="/signing" variant="secondary" icon={Signature}>
                            {t`Підписати файл`}
                        </ButtonLink>
                    )}
                </div>
            </section>

            {summary.isPending && (
                <>
                    <SkeletonCards variant="stats" count={4} />
                    <SkeletonPage header={false} />
                </>
            )}

            {summary.data && (
                <>
                    {canDocuments && (
                        <section className={[layout.colsStats, styles.stats, layout.stagger].join(" ")} aria-label={t`Показники`}>
                            <StatCard
                                label={t`Очікують мого підпису`}
                                value={formatNumber(summary.data.awaitingMyDecision)}
                                icon={Signature}
                                to="/documents?scope=AwaitingMe"
                                inverse={summary.data.awaitingMyDecision > 0}
                            />
                            <StatCard
                                label={t`Мої чернетки`}
                                value={formatNumber(summary.data.myDrafts)}
                                icon={Pencil}
                                to="/documents?scope=Authored&status=Draft"
                            />
                            <StatCard
                                label={t`Мої на підписанні`}
                                value={formatNumber(summary.data.myInSigning)}
                                icon={Hourglass}
                                to="/documents?scope=Authored&status=InSigning"
                            />
                            <StatCard
                                label={t`Підписано документів цього місяця`}
                                value={formatNumber(summary.data.signedThisMonth)}
                                icon={BadgeCheck}
                                to="/documents?scope=SignedByMe&signed=month"
                            />
                            {hasPermission(user, Permissions.signingUse) && (
                                <StatCard
                                    label={t`Збережено файлів цього місяця`}
                                    value={formatNumber(summary.data.filesSignedThisMonth)}
                                    icon={FileSignature}
                                    to="/signing"
                                />
                            )}
                        </section>
                    )}

                    <div className={layout.split}>
                        {canDocuments && (
                            <Card
                                title={t`Очікують мого підпису`}
                                subtitle={t`Документи, де зараз Ваша черга`}
                                actions={
                                    <ButtonLink to="/documents?scope=AwaitingMe" variant="ghost" size="sm" iconEnd={ArrowRight}>
                                        {t`Усі`}
                                    </ButtonLink>
                                }
                            >
                                {summary.data.awaiting.length === 0 ? (
                                    <EmptyState
                                        icon={CircleCheck}
                                        title={t`Немає документів на підпис`}
                                        text={t`Коли надійде Ваша черга, документ з'явиться тут.`}
                                    />
                                ) : (
                                    <List>
                                        {summary.data.awaiting.map(({ document, organizationCode }) => (
                                            <ListItem
                                                key={document.id}
                                                {...linkTo(organizationCode, organization?.code, `/documents/${document.id}`)}
                                                start={<Avatar name={document.authorName} photoId={document.authorPhotoId} />}
                                                title={document.title}
                                                meta={[
                                                    t`№ ${document.registrationNumber}`,
                                                    t(documentKindNames[document.kind]),
                                                    document.authorName,
                                                    ...(isElsewhere(organizationCode, organization?.code)
                                                        ? [nameOf(organizationCode)]
                                                        : []),
                                                ].join(" · ")}
                                                end={<Icon icon={ChevronRight} className={layout.muted} />}
                                            />
                                        ))}
                                    </List>
                                )}
                            </Card>
                        )}

                        {canNews && (
                            <Card
                                title={t`Новини`}
                                subtitle={t`Останні публікації`}
                                actions={
                                    <ButtonLink to="/news" variant="ghost" size="sm" iconEnd={ArrowRight}>
                                        {t`Усі`}
                                    </ButtonLink>
                                }
                            >
                                {summary.data.latestNews.length === 0 ? (
                                    <EmptyState icon={Newspaper} title={t`Новин поки немає`} />
                                ) : (
                                    <List>
                                        {summary.data.latestNews.map((article) => (
                                            <ListItem
                                                key={article.id}
                                                {...linkTo(article.organizationCode, organization?.code, `/news/${article.slug}`)}
                                                title={article.title}
                                                meta={`${t(newsCategoryNames[article.category])} · ${formatDate(article.publishedAt)}`}
                                                end={article.isPinned ? <Icon icon={Pin} size="sm" /> : undefined}
                                            />
                                        ))}
                                    </List>
                                )}
                            </Card>
                        )}
                    </div>
                </>
            )}
        </div>
    );
}
