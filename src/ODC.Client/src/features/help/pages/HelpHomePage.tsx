import { useLingui } from "@lingui/react/macro";
import { ArrowRight, Lock, Search } from "lucide-react";
import { useState } from "react";
import { Link, Navigate, useLocation, useOutletContext } from "react-router";
import { Disclosure } from "@/shared/ui/Disclosure";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { Icon } from "@/shared/ui/Icon";
import { Access } from "@/features/help/components/Manual";
import { useManual } from "@/features/help/hooks/manualContext";
import { findEntry, helpChapters, topicPath, type HelpChapter } from "@/features/help/lib/contents";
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
 * The topics of a chapter.
 * @param props The chapter.
 * @returns The list of links.
 */
function ChapterTopics({ chapter }: { readonly chapter: HelpChapter }) {
    const { t } = useLingui();
    const { has } = useManual();
    return (
        <ul className={styles.chapterTopics}>
            {chapter.topics.map((topic) => (
                <li key={topic.id}>
                    <Link to={topicPath(topic.id)}>{t(topic.title)}</Link>
                    {topic.permissions.length > 0 && !topic.permissions.some(has) && (
                        <span className={styles.locked} title={t`Потрібен дозвіл`}>
                            <Icon icon={Lock} size="sm" label={t`Потрібен дозвіл`} />
                        </span>
                    )}
                </li>
            ))}
        </ul>
    );
}

/**
 * The start page of the manual: the search and a card for every chapter (on a phone its topics are folded, so the
 * chapters fit a few screens). The former one-page manual linked to topics
 * with an anchor (`/help#documents-list`); such an address opens that page.
 * @returns The page.
 */
export function HelpHomePage() {
    const { t } = useLingui();
    const { has } = useManual();
    const location = useLocation();
    // Measured once: turning the phone must not fold a list being read.
    const [phone] = useState(() => window.matchMedia("(max-width: 767.98px)").matches);
    const openSearch = useOutletContext<HelpOutlet | undefined>()?.openSearch;
    const anchor = decodeURIComponent(location.hash.slice(1));

    if (anchor && findEntry(anchor)) {
        return <Navigate to={topicPath(anchor)} replace />;
    }

    const quick = startHere
        .map(findEntry)
        .filter((entry) => entry !== undefined)
        .filter(({ topic }) => topic.permissions.length === 0 || topic.permissions.some(has));

    return (
        <div className={styles.page}>
            <DocumentTitle>{t`Довідка`}</DocumentTitle>
            <section className={styles.hero} data-inverse>
                <p className={styles.eyebrow}>{t`Інструкція користувача`}</p>
                <h1 className={styles.title}>{t`Довідка Кабінету організаційних документів`}</h1>
                <p className={styles.lead}>
                    {t`Покрокові інструкції до кожного розділу кабінету: що де знаходиться, як виконати дію і що робити, якщо щось пішло не так.`}
                </p>
                <button type="button" className={styles.search} onClick={openSearch}>
                    <Icon icon={Search} />
                    <span>{t`Що Ви хочете зробити? Наприклад: підписати документ`}</span>
                    <kbd>Ctrl K</kbd>
                </button>
            </section>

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
                                <Icon icon={ArrowRight} size="sm" className={styles.arrow} />
                            </Link>
                        </li>
                    ))}
                </ul>
            </section>

            <section aria-labelledby="help-chapters">
                <h2 id="help-chapters" className={styles.sectionTitle}>
                    {t`Розділи довідки`}
                </h2>
                <ul className={styles.chapters}>
                    {helpChapters.map((chapter, index) => (
                        <li key={chapter.id} className={styles.chapter}>
                            <div className={styles.chapterHead}>
                                <span className={styles.chapterIcon}>
                                    <Icon icon={chapter.icon} size="lg" />
                                </span>
                                <span className={styles.chapterNumber}>{t`Розділ ${index + 1}`}</span>
                            </div>
                            <h3 className={styles.chapterTitle}>
                                <Link to={topicPath(chapter.topics[0]?.id ?? "")}>{t(chapter.title)}</Link>
                            </h3>
                            <p className={styles.chapterSummary}>{t(chapter.summary)}</p>
                            <Access permissions={chapter.permissions} />
                            {phone ? (
                                <div className={styles.folded}>
                                    <Disclosure title={t`Теми`} count={chapter.topics.length}>
                                        <ChapterTopics chapter={chapter} />
                                    </Disclosure>
                                </div>
                            ) : (
                                <ChapterTopics chapter={chapter} />
                            )}
                        </li>
                    ))}
                </ul>
            </section>
        </div>
    );
}
