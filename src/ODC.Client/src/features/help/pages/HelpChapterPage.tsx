import { useLingui } from "@lingui/react/macro";
import { ChevronRight } from "lucide-react";
import { Link } from "react-router";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { LockMark } from "@/features/help/components/LockMark";
import { Access } from "@/features/help/components/Manual";
import { Neighbours } from "@/features/help/components/Neighbours";
import { helpChapters, requiredPermissions, topicPath, type HelpChapter } from "@/features/help/lib/contents";
import styles from "./HelpChapterPage.module.css";

/**
 * Props of {@link HelpChapterPage}.
 */
interface HelpChapterPageProps {
    /** The chapter. */
    readonly chapter: HelpChapter;
}

/**
 * The page of a chapter of the manual: its topics, each with what the reader finds there.
 * @param props The chapter.
 * @returns The page.
 */
export function HelpChapterPage({ chapter }: HelpChapterPageProps) {
    const { t } = useLingui();
    const title = t(chapter.title);
    const place = helpChapters.indexOf(chapter);
    const previous = helpChapters[place - 1];
    const next = helpChapters[place + 1];

    return (
        <div className={styles.page}>
            <PageHeader
                title={title}
                documentTitle={`${title} · ${t`Довідка`}`}
                subtitle={t(chapter.summary)}
                breadcrumbs={[{ text: t`Довідка`, to: "/help" }]}
            >
                <Access permissions={chapter.permissions} />
            </PageHeader>
            <ul className={styles.topics}>
                {chapter.topics.map((topic) => (
                    <li key={topic.id} className={styles.topic}>
                        <div className={styles.text}>
                            <Link to={topicPath(topic.id)} className={styles.title}>
                                {t(topic.title)}
                            </Link>
                            <p className={styles.summary}>{t(topic.summary)}</p>
                        </div>
                        <LockMark permissions={requiredPermissions({ chapter, topic })} />
                        <Icon icon={ChevronRight} />
                    </li>
                ))}
            </ul>
            <Neighbours
                previous={previous && { id: previous.id, title: t(previous.title) }}
                next={next && { id: next.id, title: t(next.title) }}
            />
        </div>
    );
}
