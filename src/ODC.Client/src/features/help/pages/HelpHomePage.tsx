import { Plural, useLingui } from "@lingui/react/macro";
import { Search } from "lucide-react";
import { Link, Navigate, useLocation, useOutletContext } from "react-router";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { LockMark } from "@/features/help/components/LockMark";
import { SearchKey } from "@/features/help/components/SearchKey";
import { useManual } from "@/features/help/hooks/manualContext";
import {
    anchorOf,
    findChapter,
    findEntry,
    helpChapters,
    requiredPermissions,
    topicPath,
    type HelpChapter,
} from "@/features/help/lib/contents";
import styles from "./HelpHomePage.module.css";

/**
 * What the help layout gives its pages.
 */
interface HelpOutlet {
    /** Opens the search dialog. */
    readonly openSearch: () => void;
}

/**
 * The pages to start with, for somebody already signed in.
 */
const startHere = ["intro-interface", "documents-create", "documents-sign", "chats-start", "requests-new", "faq-common"];

/**
 * A chapter on the start page: what it is about and how much it holds. The link of its title covers the whole card.
 * @param props The chapter.
 * @returns The card.
 */
function ChapterCard({ chapter }: { readonly chapter: HelpChapter }) {
    const { t } = useLingui();
    return (
        <li className={styles.chapter}>
            <div className={styles.chapterHead}>
                <span className={styles.chapterIcon}>
                    <Icon icon={chapter.icon} />
                </span>
                <LockMark permissions={chapter.permissions} />
            </div>
            <h3 className={styles.chapterTitle}>
                <Link to={topicPath(chapter.id)}>{t(chapter.title)}</Link>
            </h3>
            <p className={styles.chapterSummary}>{t(chapter.summary)}</p>
            <p className={styles.chapterCount}>
                <Plural value={chapter.topics.length} one="# тема" few="# теми" many="# тем" other="# теми" />
            </p>
        </li>
    );
}

/**
 * The start page of the manual: the search, the pages to start with and a card for every chapter. The former one-page
 * manual linked to its parts with an anchor (`/help#documents-list`); such an address opens that page.
 * @returns The page.
 */
export function HelpHomePage() {
    const { t } = useLingui();
    const { has } = useManual();
    const location = useLocation();
    const openSearch = useOutletContext<HelpOutlet | undefined>()?.openSearch;
    const anchor = anchorOf(location.hash);

    if (findEntry(anchor) ?? findChapter(anchor)) {
        return <Navigate to={topicPath(anchor)} replace />;
    }

    const quick = startHere
        .map(findEntry)
        .filter((entry) => entry !== undefined)
        .filter((entry) => {
            const permissions = requiredPermissions(entry);
            return permissions.length === 0 || permissions.some(has);
        });

    return (
        <div className={styles.page}>
            <div>
                <PageHeader
                    title={t`Довідка`}
                    subtitle={t`Покрокові інструкції до кожного розділу кабінету: що де знаходиться, як виконати дію і що робити, якщо щось пішло не так.`}
                />
                <button type="button" className={styles.search} aria-keyshortcuts="Control+K Meta+K" onClick={openSearch}>
                    <Icon icon={Search} label={t`Пошук у довідці`} />
                    <span>{t`Що Ви хочете зробити?`}</span>
                    <SearchKey />
                </button>
            </div>

            <section aria-labelledby="help-start">
                <h2 id="help-start" className={styles.sectionTitle}>
                    {t`З чого почати`}
                </h2>
                <ul className={styles.quick}>
                    {quick.map(({ chapter, topic }) => (
                        <li key={topic.id}>
                            <Link to={topicPath(topic.id)} className={styles.quickLink}>
                                <Icon icon={chapter.icon} />
                                <span>{t(topic.title)}</span>
                            </Link>
                        </li>
                    ))}
                </ul>
            </section>

            <section aria-labelledby="help-chapters">
                <h2 id="help-chapters" className={styles.sectionTitle}>
                    {t`Розділи`}
                </h2>
                <ul className={styles.chapters}>
                    {helpChapters.map((chapter) => (
                        <ChapterCard key={chapter.id} chapter={chapter} />
                    ))}
                </ul>
            </section>
        </div>
    );
}
