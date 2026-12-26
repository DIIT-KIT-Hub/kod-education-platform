import { useLingui } from "@lingui/react/macro";
import { SearchX } from "lucide-react";
import { createElement, Suspense, useEffect, useRef, useState, type RefObject } from "react";
import { Link, useLocation, useParams } from "react-router";
import { ButtonLink } from "@/shared/ui/Button";
import { Disclosure } from "@/shared/ui/Disclosure";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { Access } from "@/features/help/components/Manual";
import manual from "@/features/help/components/Manual.module.css";
import { Neighbours } from "@/features/help/components/Neighbours";
import {
    anchorOf,
    findChapter,
    findEntry,
    neighboursOf,
    requiredPermissions,
    topicPath,
    type HelpEntry,
} from "@/features/help/lib/contents";
import { hasPage, lazyPage } from "@/features/help/lib/pages";
import { headingIds } from "@/features/help/lib/search";
import { HelpChapterPage } from "./HelpChapterPage";
import styles from "./HelpTopicPage.module.css";

/** A page with fewer subheadings is short enough without "On this page". */
const fewestHeadings = 3;

/**
 * The content of a page (suspends until its module is loaded).
 * @param props The language and the topic.
 * @returns The content.
 */
function PageContent({ language, id }: { readonly language: string; readonly id: string }) {
    const page = lazyPage(language, id);
    return page ? createElement(page) : null;
}

/**
 * A subheading of the page for "On this page".
 */
interface Heading {
    /** The anchor. */
    readonly id: string;
    /** The text. */
    readonly text: string;
}

/**
 * The subheadings found on a page.
 */
interface PageHeadings {
    /** The page they belong to (language and topic). */
    readonly page: string;
    /** The subheadings in reading order. */
    readonly items: readonly Heading[];
}

/**
 * Gives the subheadings of a page their anchors and makes them able to take the focus of a link that leads to them.
 * @param content The content of the page.
 * @returns The subheadings.
 */
function readHeadings(content: HTMLElement): Heading[] {
    const headings = [...content.querySelectorAll("h2")];
    const texts = headings.map((heading) => heading.textContent.trim());
    const ids = headingIds(texts);
    return headings.map((heading, index) => {
        const id = ids[index] ?? "";
        heading.id = id;
        heading.tabIndex = -1;
        return { id, text: texts[index] ?? "" };
    });
}

/**
 * Props of {@link ContentReady}.
 */
interface ContentReadyProps {
    /** The element that holds the content. */
    readonly container: RefObject<HTMLDivElement | null>;
    /** The page (language and topic). */
    readonly page: string;
    /** How many of its subheadings are shown in "On this page". */
    readonly shown: number;
    /** Where to report the subheadings: a state setter, so it never changes. */
    readonly onHeadings: (update: (known: PageHeadings) => PageHeadings) => void;
}

/**
 * Works on the content once it is in place: reports the subheadings, also those that come later (a page may load its
 * tables from the server), and takes the reader to the section of the address (a search result or a link to a section).
 * @param props The content element, the page and where to report its subheadings.
 * @returns Nothing visible.
 */
function ContentReady({ container, page, shown, onHeadings }: ContentReadyProps) {
    const location = useLocation();
    const arrived = useRef("");

    // A passive effect: a layout effect of this child would run before React attaches the ref of the content element
    // around it (a page opened again renders in one commit), and would find no headings.
    useEffect(() => {
        const element = container.current;
        if (!element) {
            return;
        }

        const read = () => {
            const items = readHeadings(element);
            onHeadings((known) =>
                known.page === page && known.items.map((item) => item.id).join() === items.map((item) => item.id).join()
                    ? known
                    : { page, items },
            );
        };
        read();
        const observer = new MutationObserver(read);
        observer.observe(element, { childList: true, subtree: true });
        return () => observer.disconnect();
    }, [container, page, onHeadings]);

    // Once per navigation, and only after the headings are shown: "On this page" above the text of a narrow window moves
    // everything under it. The scroll of a page without a section is the router's (ScrollRestoration).
    useEffect(() => {
        const target = anchorOf(location.hash);
        if (shown === 0 || !target || arrived.current === location.key) {
            return;
        }

        const section = document.getElementById(target);
        if (section) {
            arrived.current = location.key;
            section.scrollIntoView({ block: "start" });
            section.focus({ preventScroll: true });
        }
    }, [shown, location.hash, location.key]);

    return null;
}

/**
 * The links to the subheadings of the page. Each holds the whole address of its section, so it can be copied and sent.
 * @param props The headings and the one being read.
 * @returns The list.
 */
function SectionLinks({ headings, current }: { readonly headings: readonly Heading[]; readonly current?: string | null }) {
    return (
        <ul className={styles.contents}>
            {headings.map((heading) => (
                <li key={heading.id}>
                    <Link to={{ hash: heading.id }} aria-current={heading.id === current ? "location" : undefined}>
                        {heading.text}
                    </Link>
                </li>
            ))}
        </ul>
    );
}

/**
 * "On this page" of a window without room for a column beside the text: the subheadings in a folding panel above it.
 * @param props The headings.
 * @returns The panel.
 */
function FoldedContents({ headings }: { readonly headings: readonly Heading[] }) {
    const { t } = useLingui();
    return (
        <div className={styles.folded}>
            <Disclosure title={t`На цій сторінці`} count={headings.length}>
                <SectionLinks headings={headings} />
            </Disclosure>
        </div>
    );
}

/**
 * Finds the section being read: the last one whose heading is above the reading line (a little below the sticky
 * header), and at the end of the page its last one, whose heading may never get that far.
 * @param headings The headings.
 * @returns The anchor of the section, or null above the first one.
 */
function sectionInSight(headings: readonly Heading[]): string | null {
    const root = document.documentElement;
    if (root.scrollHeight > window.innerHeight && window.scrollY + window.innerHeight >= root.scrollHeight - 2) {
        return headings.at(-1)?.id ?? null;
    }

    const line = 7.5 * (Number.parseFloat(getComputedStyle(root).fontSize) || 16);
    return (
        headings.findLast((heading) => (document.getElementById(heading.id)?.getBoundingClientRect().top ?? Infinity) <= line)?.id ?? null
    );
}

/**
 * "On this page" beside the text on wide screens: the subheadings of the page, the one being read marked.
 * @param props The headings.
 * @returns The list.
 */
function OnThisPage({ headings }: { readonly headings: readonly Heading[] }) {
    const { t } = useLingui();
    const [current, setCurrent] = useState<string | null>(null);

    useEffect(() => {
        const update = () => setCurrent(sectionInSight(headings));
        update();
        window.addEventListener("scroll", update, { passive: true });
        return () => window.removeEventListener("scroll", update);
    }, [headings]);

    return (
        <nav className={styles.toc} aria-label={t`На цій сторінці`}>
            <p className={styles.tocTitle}>{t`На цій сторінці`}</p>
            <SectionLinks headings={headings} current={current} />
        </nav>
    );
}

/**
 * One topic of the manual.
 * @param props The topic with its chapter and the language.
 * @returns The page.
 */
function Topic({ entry, language }: { readonly entry: HelpEntry; readonly language: string }) {
    const { t } = useLingui();
    const content = useRef<HTMLDivElement>(null);
    const [headings, setHeadings] = useState<PageHeadings>({ page: "", items: [] });
    const { chapter, topic } = entry;
    const { previous, next } = neighboursOf(topic.id);
    const page = `${language}/${topic.id}`;
    const shown = headings.page === page ? headings.items : [];
    const listed = shown.length >= fewestHeadings;

    return (
        <div className={styles.layout}>
            <article className={styles.article}>
                <PageHeader
                    title={t(topic.title)}
                    documentTitle={`${t(topic.title)} · ${t`Довідка`}`}
                    subtitle={t(topic.summary)}
                    breadcrumbs={[
                        { text: t`Довідка`, to: "/help" },
                        { text: t(chapter.title), to: topicPath(chapter.id) },
                    ]}
                >
                    <Access permissions={requiredPermissions(entry)} />
                </PageHeader>
                {listed && <FoldedContents key={topic.id} headings={shown} />}

                <div ref={content} className={manual.prose}>
                    <Suspense fallback={<SkeletonText lines={8} />}>
                        <PageContent language={language} id={topic.id} />
                        <ContentReady container={content} page={page} shown={shown.length} onHeadings={setHeadings} />
                    </Suspense>
                </div>

                <div className={styles.support}>
                    <div>
                        <p className={styles.supportTitle}>{t`Не знайшли відповіді?`}</p>
                        <p className={styles.supportText}>{t`Напишіть у підтримку — відповідь прийде в кабінет.`}</p>
                    </div>
                    <ButtonLink to="/requests/new" variant="secondary" size="sm">
                        {t`Створити звернення`}
                    </ButtonLink>
                </div>

                <Neighbours
                    previous={previous && { id: previous.topic.id, title: t(previous.topic.title) }}
                    next={next && { id: next.topic.id, title: t(next.topic.title) }}
                />
            </article>
            {listed && <OnThisPage key={topic.id} headings={shown} />}
        </div>
    );
}

/**
 * The answer to an address the manual does not have.
 * @returns The page.
 */
function MissingPage() {
    const { t } = useLingui();
    return (
        <div className={styles.missing}>
            <DocumentTitle>{t`Сторінку довідки не знайдено`}</DocumentTitle>
            <EmptyState
                page
                icon={SearchX}
                title={t`Такої сторінки в довідці немає`}
                text={t`Можливо, посилання застаріло. Скористайтеся пошуком або відкрийте зміст довідки.`}
            >
                <ButtonLink to="/help" variant="secondary">
                    {t`До огляду довідки`}
                </ButtonLink>
            </EmptyState>
        </div>
    );
}

/**
 * A page of the manual by its address: a chapter with its topics, one topic, or word that there is no such page.
 * @returns The page.
 */
export function HelpTopicPage() {
    const { i18n } = useLingui();
    const { topicId = "" } = useParams();
    const language = i18n.locale === "en" ? "en" : "uk";
    const chapter = findChapter(topicId);
    if (chapter) {
        return <HelpChapterPage chapter={chapter} />;
    }

    const entry = findEntry(topicId);
    return entry && hasPage(language, topicId) ? <Topic entry={entry} language={language} /> : <MissingPage />;
}
