import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import {
    ArrowRight,
    BadgeCheck,
    ChevronRight,
    CircleCheck,
    ClipboardList,
    FilePlus,
    FileClock,
    FileSignature,
    Hourglass,
    Newspaper,
    Pencil,
    Pin,
    ScrollText,
    Signature,
} from "lucide-react";
import { dashboardQuery } from "@/shared/api/dashboard";
import { isElsewhere, linkTo } from "@/shared/api/organization";
import type { DashboardOrganizationDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { formatDate, formatNumber, kyivHour } from "@/shared/i18n/format";
import { addressName } from "@/shared/i18n/vocative";
import { hasPermission, Permissions, useCurrentUser, useOrganization, useOrganizationNames } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonCards, SkeletonPage } from "@/shared/ui/Skeleton";
import { StatCard } from "@/shared/ui/StatCard";
import styles from "./HomePage.module.css";

/** The greetings of the day, by the hour in Kyiv. */
const greetings = { morning: msg`Доброго ранку`, day: msg`Добрий день`, evening: msg`Добрий вечір` } as const;

/**
 * The home page: greeting, key figures, documents awaiting the user and the latest news
 * of the cabinet (everyone reads them; a person without documents sees them alone, over the whole width).
 * @returns The page.
 */
export function HomePage() {
    const { t, i18n } = useLingui();
    const user = useCurrentUser();
    const organization = useOrganization();
    const nameOf = useOrganizationNames();
    const summary = useQuery(dashboardQuery);
    const canDocuments = hasPermission(user, Permissions.documentsView);
    const canCreate = hasPermission(user, Permissions.documentsCreate);
    const canSign = hasPermission(user, Permissions.signingUse);
    const parts = user.fullName.split(" ").filter(Boolean);
    const name = addressName(parts[1] ?? user.fullName, i18n.locale);
    const hour = kyivHour(new Date());
    const greeting = t(greetings[hour < 5 || hour >= 18 ? "evening" : hour < 12 ? "morning" : "day"]);

    /**
     * Where a figure leads. It counts every organization of the person while a page shows one: the page's organization
     * when it holds some of what is counted (or nobody does), else the first one that does.
     * @param figure Reads the figure of an organization.
     * @param path The page with the counted items.
     * @returns The route of this organization, or the address of the other one.
     */
    function target(figure: (item: DashboardOrganizationDto) => number, path: string) {
        const holders = summary.data?.organizations.filter((item) => figure(item) > 0) ?? [];
        const here = holders.some((item) => !isElsewhere(item.organizationCode, organization?.code));
        return linkTo(here ? undefined : holders[0]?.organizationCode, organization?.code, path);
    }

    const awaitingTarget = target((item) => item.awaitingMyDecision, "/documents?scope=AwaitingMe");

    return (
        <div>
            <PageHeader
                title={name ? t`${greeting}, ${name}!` : t`${greeting}!`}
                documentTitle={t`Головна`}
                actions={
                    (canCreate || canSign) && (
                        <>
                            {canSign && (
                                <ButtonLink to="/signing" variant="secondary" icon={Signature}>
                                    {t`Підписати файл`}
                                </ButtonLink>
                            )}
                            {canCreate && (
                                <ButtonLink to="/documents/new" icon={FilePlus}>
                                    {t`Новий документ`}
                                </ButtonLink>
                            )}
                        </>
                    )
                }
            />

            {summary.isPending && (
                <div className={layout.stackLg}>
                    {canDocuments && <SkeletonCards variant="stats" count={canSign ? 6 : 5} />}
                    <SkeletonPage header={false} />
                </div>
            )}

            {summary.data && (
                <div className={[layout.stackLg, styles.page].join(" ")}>
                    {canDocuments && (
                        <section className={[layout.colsStats, styles.stats, layout.stagger].join(" ")} aria-label={t`Показники`}>
                            <StatCard
                                label={t`Очікують на мене`}
                                value={formatNumber(summary.data.awaitingMyDecision)}
                                icon={FileClock}
                                {...awaitingTarget}
                                inverse={summary.data.awaitingMyDecision > 0}
                            />
                            <StatCard
                                label={t`Доручення до виконання`}
                                value={formatNumber(summary.data.resolutionsToDo)}
                                icon={ClipboardList}
                                {...target((item) => item.resolutionsToDo, "/documents/resolutions?scope=Assigned&state=ToDo")}
                            />
                            <StatCard
                                label={t`Мої чернетки`}
                                value={formatNumber(summary.data.myDrafts)}
                                icon={Pencil}
                                {...target((item) => item.myDrafts, "/documents?scope=Authored&status=Draft")}
                            />
                            <StatCard
                                label={t`Мої документи на розгляді`}
                                value={formatNumber(summary.data.myInSigning)}
                                icon={Hourglass}
                                {...target((item) => item.myInSigning, "/documents?scope=Authored&status=InSigning")}
                            />
                            <StatCard
                                label={t`Підписано цього місяця`}
                                value={formatNumber(summary.data.signedThisMonth)}
                                icon={BadgeCheck}
                                {...target((item) => item.signedThisMonth, "/documents?scope=SignedByMe&signed=month")}
                            />
                            {canSign && (
                                <StatCard
                                    label={t`Збережено файлів цього місяця`}
                                    value={formatNumber(summary.data.filesSignedThisMonth)}
                                    icon={FileSignature}
                                    {...target((item) => item.filesSignedThisMonth, "/signing")}
                                />
                            )}
                            {summary.data.expiringContracts > 0 && (
                                <StatCard
                                    label={t`Договори, строк дії яких закінчується`}
                                    value={formatNumber(summary.data.expiringContracts)}
                                    icon={ScrollText}
                                    {...target((item) => item.expiringContracts, `/contracts?state=Expiring&responsible=${user.id}`)}
                                    inverse
                                />
                            )}
                        </section>
                    )}

                    <div className={canDocuments ? layout.split : undefined}>
                        {canDocuments && (
                            <Card
                                title={t`Очікують на мене`}
                                subtitle={t`Документи, де зараз Ваша черга`}
                                actions={
                                    <ButtonLink {...awaitingTarget} variant="ghost" size="sm" iconEnd={ArrowRight}>
                                        {t`Усі документи`}
                                    </ButtonLink>
                                }
                            >
                                {summary.data.awaiting.length === 0 ? (
                                    <EmptyState
                                        icon={CircleCheck}
                                        title={t`Немає документів, що очікують на Вас`}
                                        text={t`Коли надійде Ваша черга, документ з'явиться тут.`}
                                    />
                                ) : (
                                    <List>
                                        {summary.data.awaiting.map(({ document, organizationCode }) => {
                                            const dueAt = document.dueAt ?? document.acquaintance?.dueAt;
                                            return (
                                                <ListItem
                                                    key={document.id}
                                                    {...linkTo(organizationCode, organization?.code, `/documents/${document.id}`)}
                                                    start={<Avatar name={document.authorName} photoId={document.authorPhotoId} />}
                                                    title={document.title}
                                                    meta={[
                                                        t(numberLabel(document.registrationNumber)),
                                                        document.type.name,
                                                        document.authorName,
                                                        ...(document.acquaintance ? [t`на ознайомлення`] : []),
                                                        ...(isElsewhere(organizationCode, organization?.code)
                                                            ? [nameOf(organizationCode)]
                                                            : []),
                                                    ].join(" · ")}
                                                    end={
                                                        <span className={styles.end}>
                                                            {dueAt && <DeadlineBadge dueAt={dueAt} />}
                                                            <Icon icon={ChevronRight} className={layout.muted} />
                                                        </span>
                                                    }
                                                />
                                            );
                                        })}
                                    </List>
                                )}
                            </Card>
                        )}

                        <Card
                            title={t`Останні новини`}
                            actions={
                                <ButtonLink to="/news" variant="ghost" size="sm" iconEnd={ArrowRight}>
                                    {t`Усі новини`}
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
                                            to={`/news/${article.slug}`}
                                            title={article.title}
                                            meta={`${article.category.name} · ${formatDate(article.publishedAt)}`}
                                            end={
                                                article.isPinned ? (
                                                    <span title={t`Закріплено`}>
                                                        <Icon icon={Pin} size="sm" className={layout.muted} />
                                                        <span className={layout.visuallyHidden}>{t`Закріплено`}</span>
                                                    </span>
                                                ) : undefined
                                            }
                                        />
                                    ))}
                                </List>
                            )}
                        </Card>
                    </div>
                </div>
            )}
        </div>
    );
}
