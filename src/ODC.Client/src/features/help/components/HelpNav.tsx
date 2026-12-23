import { useLingui } from "@lingui/react/macro";
import { ChevronRight } from "lucide-react";
import { useEffect, useId, useRef, useState } from "react";
import { NavLink, useParams } from "react-router";
import { Icon } from "@/shared/ui/Icon";
import { helpChapters, requiredPermissions, topicPath, type HelpChapter } from "@/features/help/lib/contents";
import styles from "./HelpLayout.module.css";
import { LockMark } from "./LockMark";

/**
 * Props of {@link HelpNav}.
 */
interface HelpNavProps {
    /** Called when the reader chooses a page (the drawer closes). */
    readonly onNavigate?: () => void;
}

/**
 * The chapters of the manual with their pages: the title of a chapter opens its page, the button beside it unfolds its
 * topics. The chapter of the open page is unfolded and that page is kept in sight; the reader may fold and unfold every
 * chapter. Pages of features the reader cannot use show a lock (they stay readable).
 * @param props What to do when a page is chosen.
 * @returns The navigation.
 */
export function HelpNav({ onNavigate }: HelpNavProps) {
    const { t } = useLingui();
    const { topicId = "" } = useParams();
    const nav = useRef<HTMLElement>(null);
    const prefix = useId();
    const [unfolded, setUnfolded] = useState<ReadonlySet<string>>(new Set());
    // The page on which the reader folded its own chapter: on another page the chapter is unfolded again.
    const [foldedOn, setFoldedOn] = useState<string | null>(null);

    // Only the contents scroll: scrollIntoView would move the page too.
    useEffect(() => {
        const list = nav.current;
        const link = list?.querySelector('[aria-current="page"]');
        if (!list || !link) {
            return;
        }

        const room = list.getBoundingClientRect();
        const place = link.getBoundingClientRect();
        if (place.top < room.top || place.bottom > room.bottom) {
            list.scrollTop += place.top - room.top - (room.height - place.height) / 2;
        }
    }, [topicId]);

    /**
     * Tells whether a chapter is the open page or holds it.
     * @param chapter The chapter.
     * @returns Whether it does.
     */
    function isCurrent(chapter: HelpChapter): boolean {
        return chapter.id === topicId || chapter.topics.some((topic) => topic.id === topicId);
    }

    /**
     * Tells whether the topics of a chapter show.
     * @param chapter The chapter.
     * @returns Whether they do.
     */
    function isOpen(chapter: HelpChapter): boolean {
        return isCurrent(chapter) ? foldedOn !== topicId : unfolded.has(chapter.id);
    }

    /**
     * Folds or unfolds a chapter.
     * @param chapter The chapter.
     */
    function toggle(chapter: HelpChapter): void {
        if (isCurrent(chapter)) {
            setFoldedOn(isOpen(chapter) ? topicId : null);
            return;
        }

        const next = new Set(unfolded);
        if (!next.delete(chapter.id)) {
            next.add(chapter.id);
        }

        setUnfolded(next);
    }

    return (
        <nav ref={nav} className={styles.nav} aria-label={t`Зміст довідки`}>
            <NavLink to="/help" end className={styles.navLink} onClick={onNavigate}>
                {t`Огляд довідки`}
            </NavLink>
            <ul className={styles.chapters}>
                {helpChapters.map((chapter) => {
                    const title = t(chapter.title);
                    const list = `${prefix}-${chapter.id}`;
                    return (
                        <li key={chapter.id}>
                            <div className={styles.chapterRow}>
                                <NavLink to={topicPath(chapter.id)} className={styles.navLink} onClick={onNavigate}>
                                    <Icon icon={chapter.icon} />
                                    <span>{title}</span>
                                </NavLink>
                                <button
                                    type="button"
                                    className={styles.chapterToggle}
                                    aria-expanded={isOpen(chapter)}
                                    aria-controls={list}
                                    aria-label={t`Теми розділу «${title}»`}
                                    onClick={() => toggle(chapter)}
                                >
                                    <Icon icon={ChevronRight} />
                                </button>
                            </div>
                            <ul id={list} className={styles.topics} hidden={!isOpen(chapter)}>
                                {chapter.topics.map((topic) => (
                                    <li key={topic.id}>
                                        <NavLink to={topicPath(topic.id)} className={styles.topicLink} onClick={onNavigate}>
                                            <span>{t(topic.title)}</span>
                                            <LockMark permissions={requiredPermissions({ chapter, topic })} />
                                        </NavLink>
                                    </li>
                                ))}
                            </ul>
                        </li>
                    );
                })}
            </ul>
        </nav>
    );
}
