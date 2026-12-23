import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BookOpen, CloudOff, CornerDownLeft, FileText, RotateCw, Search, SearchX, X } from "lucide-react";
import {
    startTransition,
    useEffect,
    useLayoutEffect,
    useRef,
    useState,
    type ComponentType,
    type KeyboardEvent,
    type MouseEvent,
} from "react";
import { useNavigate } from "react-router";
import { insideQuotes } from "@/shared/lib/quotes";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { SkeletonText } from "@/shared/ui/Skeleton";
import layout from "@/shared/styles/layout.module.css";
import { helpPermissionsQuery, systemRolesQuery } from "@/features/help/api/helpApi";
import { useManual } from "@/features/help/hooks/manualContext";
import { findEntry, helpChapters, helpEntries, requiredPermissions, topicPath } from "@/features/help/lib/contents";
import { loadPages } from "@/features/help/lib/pages";
import {
    indexManual,
    noResults,
    readPage,
    searchManual,
    type SearchDocument,
    type SearchIndex,
    type SnippetPart,
} from "@/features/help/lib/search";
import styles from "./HelpSearch.module.css";

/**
 * Props of the search dialog.
 */
interface HelpSearchProps {
    /** Whether the dialog is open. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * The content of the pages in one language.
 */
interface LoadedPages {
    /** The language. */
    readonly locale: string;
    /** The content of each topic. */
    readonly pages: ReadonlyMap<string, ComponentType>;
}

/**
 * A page the reader can open from the dialog.
 */
interface Choice {
    /** The topic or the chapter. */
    readonly id: string;
    /** The address with the section. */
    readonly to: string;
    /** The title of the page. */
    readonly title: string;
    /** Where it stands: its chapter and the section the address leads to. */
    readonly path: string;
    /** The text around the match; empty for a page offered before any query. */
    readonly snippet: readonly SnippetPart[];
    /** Whether it is the page of a whole chapter. */
    readonly isChapter: boolean;
}

/**
 * What is looked for most often, the most useful first; the reader gets the first ones they have the permissions for.
 */
const popularTopics = [
    "documents-sign",
    "documents-create",
    "account-forgot",
    "signing-verify",
    "profile-security",
    "requests-new",
    "chats-start",
    "account-recovery",
    "intro-interface",
];

/**
 * How many of {@link popularTopics} are offered.
 */
const popularCount = 6;

/**
 * The shortest query that is looked for.
 */
const shortestQuery = 2;

/**
 * How long the reader must pause before the outcome is announced to a screen reader (milliseconds).
 */
const announcementDelay = 800;

/**
 * The element of the list of pages.
 */
const listId = "help-search-results";

/**
 * The element of a page in the list.
 * @param choice The page.
 * @returns Its identifier.
 */
function optionId(choice: Choice): string {
    return `help-hit-${choice.id}`;
}

/**
 * Renders every page once, hidden, and reads its text into the search index (one source for the pages and the search).
 * Nothing of it is drawn (`hidden`), so the browser never loads the screenshots: they are lazy, and a lazy image waits
 * until it comes near the window.
 * @param props The pages and where to put the index.
 * @returns The hidden pages.
 */
function Indexer({
    pages,
    locale,
    onIndexed,
}: {
    readonly pages: ReadonlyMap<string, ComponentType>;
    readonly locale: string;
    readonly onIndexed: (index: SearchIndex) => void;
}) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);

    useLayoutEffect(() => {
        const topics = helpEntries.flatMap(({ chapter, topic }): SearchDocument[] => {
            const element = root.current?.querySelector<HTMLElement>(`[data-search-page="${topic.id}"]`);
            return element
                ? [{ id: topic.id, chapter: t(chapter.title), title: t(topic.title), summary: t(topic.summary), ...readPage(element) }]
                : [];
        });
        // The page of a chapter lists its topics: it comes after them, for equal results keep this order.
        const chapters = helpChapters.map((chapter): SearchDocument => ({
            id: chapter.id,
            isChapter: true,
            chapter: "",
            title: t(chapter.title),
            summary: t(chapter.summary),
            headings: [],
            text: chapter.topics.map((topic) => t(topic.title)).join(" · "),
        }));
        onIndexed(indexManual([...topics, ...chapters], locale));
    }, [t, locale, onIndexed]);

    return (
        <div ref={root} hidden>
            {[...pages].map(([id, Content]) => (
                <div key={id} data-search-page={id}>
                    <Content />
                </div>
            ))}
        </div>
    );
}

/**
 * Props of {@link Choices}.
 */
interface ChoicesProps {
    /** What the list is, for screen readers. */
    readonly label: string;
    /** The pages. */
    readonly choices: readonly Choice[];
    /** The number of the selected one, or -1. */
    readonly selected: number;
    /** Selects one (the pointer moved over it). */
    readonly onSelect: (position: number) => void;
    /** Opens one. */
    readonly onChoose: (choice: Choice) => void;
}

/**
 * The pages to choose from. The focus stays in the search field, which moves through them (`aria-activedescendant`).
 * @param props The pages.
 * @returns The list.
 */
function Choices({ label, choices, selected, onSelect, onChoose }: ChoicesProps) {
    /**
     * Selects the page under the pointer, but only when the pointer itself moved: the list scrolled by the arrows also
     * brings another page under it.
     * @param event The movement.
     * @param position The number of the page.
     */
    function onMouseMove(event: MouseEvent, position: number): void {
        if (position !== selected && (event.movementX !== 0 || event.movementY !== 0)) {
            onSelect(position);
        }
    }

    return (
        <ul id={listId} role="listbox" className={styles.list} aria-label={label}>
            {choices.map((choice, position) => (
                // The keyboard moves through the pages from the search field.
                // eslint-disable-next-line jsx-a11y/click-events-have-key-events -- see above
                <li
                    key={choice.id}
                    id={optionId(choice)}
                    role="option"
                    aria-selected={position === selected}
                    className={styles.hit}
                    onMouseMove={(event) => onMouseMove(event, position)}
                    onClick={() => onChoose(choice)}
                >
                    <Icon icon={choice.isChapter ? BookOpen : FileText} className={styles.hitIcon} />
                    <span className={styles.hitText}>
                        <span className={styles.hitTitle}>{choice.title}</span>
                        <span className={styles.hitPath}>{choice.path}</span>
                        {choice.snippet.length > 0 && (
                            <span className={styles.snippet}>
                                {choice.snippet.map((part, number) =>
                                    part.match ? <mark key={number}>{part.text}</mark> : <span key={number}>{part.text}</span>,
                                )}
                            </span>
                        )}
                    </span>
                    <Icon icon={CornerDownLeft} className={styles.enter} />
                </li>
            ))}
        </ul>
    );
}

/**
 * The search of the manual (opened with the header button or Ctrl + K): every word of the query must appear on a page, in
 * any form or by another name; titles count most. Arrows move through the results, Enter opens one, Escape closes and
 * keeps the query for the next time. Before a query it offers the pages people look for most, and where nothing is found
 * the contents and the support (leaving the manual closes the search with it).
 * @param props Whether it is open.
 * @returns The dialog.
 */
export function HelpSearch({ open, onClose }: HelpSearchProps) {
    const { t, i18n } = useLingui();
    const { has } = useManual();
    const navigate = useNavigate();
    const dialog = useRef<HTMLDialogElement>(null);
    const input = useRef<HTMLInputElement>(null);
    const results = useRef<HTMLDivElement>(null);
    const [query, setQuery] = useState("");
    const [active, setActive] = useState<number | null>(null);
    const [loaded, setLoaded] = useState<LoadedPages | null>(null);
    const [index, setIndex] = useState<SearchIndex | null>(null);
    const [attempt, setAttempt] = useState(0);
    const [failedAttempt, setFailedAttempt] = useState<number | null>(null);
    const [announcement, setAnnouncement] = useState("");
    // The pages of the permissions and the roles are built from these answers: the index waits for them (or their failure).
    const permissions = useQuery({ ...helpPermissionsQuery, enabled: open });
    const roles = useQuery({ ...systemRolesQuery, enabled: open });

    const locale = i18n.locale;
    const loadedLocale = loaded?.locale;
    const pages = loaded?.locale === locale ? loaded.pages : null;
    const current = index?.locale === locale ? index : null;
    const asked = query.trim().length >= shortestQuery;
    const failed = !pages && failedAttempt === attempt;
    const found = asked && current ? searchManual(current, query) : noResults;
    const nothing = asked && current !== null && found.total === 0;
    const corrected = found.corrected === null ? null : insideQuotes(found.corrected);

    const choices: Choice[] = asked
        ? found.hits.map((hit) => ({
              id: hit.id,
              to: topicPath(hit.id) + (hit.heading ? `#${hit.heading.id}` : ""),
              title: hit.title,
              path: hit.isChapter ? t`Розділ довідки` : [hit.chapter, hit.heading?.text].filter(Boolean).join(" › "),
              snippet: hit.snippet,
              isChapter: hit.isChapter,
          }))
        : popularTopics
              .flatMap((id) => findEntry(id) ?? [])
              .filter((entry) => {
                  const needed = requiredPermissions(entry);
                  return needed.length === 0 || needed.some(has);
              })
              .slice(0, popularCount)
              .map(({ chapter, topic }) => ({
                  id: topic.id,
                  to: topicPath(topic.id),
                  title: t(topic.title),
                  path: t(chapter.title),
                  snippet: [],
                  isChapter: false,
              }));
    // Enter opens the best result at once, but none of the offered pages before one is chosen.
    const selected = Math.min(active ?? (asked ? 0 : -1), choices.length - 1);
    const selectedChoice = choices[selected];

    const { total } = found;
    let outcome = "";
    if (open && nothing) {
        outcome = t`Нічого не знайдено`;
    } else if (open && total > 0) {
        const count = t`Знайдено сторінок: ${total}`;
        outcome = corrected === null ? count : `${t`Показано результати для «${corrected}».`} ${count}`;
    }

    useEffect(() => {
        const element = dialog.current;
        if (open && element && !element.open) {
            element.showModal();
            input.current?.focus();
            input.current?.select();
        } else if (!open && element?.open) {
            element.close();
        }
    }, [open]);

    // The pages load the first time the search opens (and again in another language or after a failure).
    useEffect(() => {
        if (!open || loadedLocale === locale) {
            return;
        }

        let cancelled = false;
        loadPages(
            locale,
            helpEntries.map((entry) => entry.topic.id),
        ).then(
            (all) => {
                if (!cancelled) {
                    // Rendering every page takes a moment: typing goes first.
                    startTransition(() => setLoaded({ locale, pages: all }));
                }
            },
            () => {
                if (!cancelled) {
                    setFailedAttempt(attempt);
                }
            },
        );
        return () => {
            cancelled = true;
        };
    }, [open, locale, loadedLocale, attempt]);

    // The outcome is read out once the reader stops typing, not at every key.
    useEffect(() => {
        const timer = setTimeout(() => setAnnouncement(outcome), announcementDelay);
        return () => clearTimeout(timer);
    }, [outcome]);

    /**
     * Opens a page and forgets the query.
     * @param choice The page.
     */
    function choose(choice: Choice): void {
        onClose();
        setQuery("");
        setActive(null);
        void navigate(choice.to);
    }

    /**
     * Takes a changed query: the selection and the list start anew.
     * @param value The query.
     */
    function onQuery(value: string): void {
        setQuery(value);
        setActive(null);
        if (results.current) {
            results.current.scrollTop = 0;
        }
    }

    /**
     * Moves through the pages with the arrows and opens the selected one with Enter; every other key (Home and End too)
     * belongs to the text, and so does each key while an input method composes a word.
     * @param event The key.
     */
    function onKeyDown(event: KeyboardEvent<HTMLInputElement>): void {
        if (event.nativeEvent.isComposing || choices.length === 0) {
            return;
        }

        if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            event.preventDefault();
            const last = choices.length - 1;
            const next = event.key === "ArrowDown" ? (selected >= last ? 0 : selected + 1) : selected <= 0 ? last : selected - 1;
            const choice = choices[next];
            setActive(next);
            if (choice) {
                document.getElementById(optionId(choice))?.scrollIntoView({ block: "nearest" });
            }
        } else if (event.key === "Enter" && selectedChoice) {
            event.preventDefault();
            choose(selectedChoice);
        }
    }

    /**
     * Loads the pages again; the focus goes back to the field, for the button that had it disappears.
     */
    function retry(): void {
        setAttempt(attempt + 1);
        input.current?.focus();
    }

    /**
     * Closes the dialog on a click on its backdrop and on a link inside it that leads to another page (one opened in a new
     * tab leaves the search as it is).
     * @param event The click.
     */
    function onClick(event: MouseEvent<HTMLDialogElement>): void {
        const followed = event.defaultPrevented && event.target instanceof Element && event.target.closest("a") !== null;
        if (event.target === event.currentTarget || followed) {
            onClose();
        }
    }

    return (
        // The backdrop click closes like Escape, which the native dialog handles from the keyboard.
        // eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions -- see above
        <dialog
            ref={dialog}
            className={styles.dialog}
            aria-label={t`Пошук у довідці`}
            onCancel={(event) => {
                event.preventDefault();
                onClose();
            }}
            onClick={onClick}
        >
            <div className={styles.panel}>
                <div className={styles.field}>
                    <Icon icon={Search} />
                    {/* Not type="search": there Escape would empty the field instead of closing the dialog. */}
                    <input
                        ref={input}
                        type="text"
                        enterKeyHint="go"
                        maxLength={120}
                        aria-label={t`Пошук у довідці`}
                        value={query}
                        placeholder={t`Наприклад: підписати документ`}
                        onChange={(event) => onQuery(event.target.value)}
                        onKeyDown={onKeyDown}
                        role="combobox"
                        aria-autocomplete="list"
                        aria-haspopup="listbox"
                        aria-expanded={choices.length > 0}
                        aria-controls={choices.length > 0 ? listId : undefined}
                        aria-activedescendant={selectedChoice ? optionId(selectedChoice) : undefined}
                        autoComplete="off"
                        autoCapitalize="none"
                        spellCheck={false}
                    />
                    <kbd className={styles.key} aria-hidden="true">
                        Esc
                    </kbd>
                    <button type="button" className={styles.close} aria-label={t`Закрити`} onClick={onClose}>
                        <Icon icon={X} />
                    </button>
                </div>

                <div ref={results} className={styles.results}>
                    {!asked && <p className={styles.caption} aria-hidden="true">{t`Часто шукають`}</p>}
                    {corrected !== null && <p className={styles.caption}>{t`Показано результати для «${corrected}».`}</p>}
                    {choices.length > 0 && (
                        <Choices
                            label={asked ? t`Результати пошуку` : t`Часто шукають`}
                            choices={choices}
                            selected={selected}
                            onSelect={setActive}
                            onChoose={choose}
                        />
                    )}
                    {open && asked && !current && !failed && (
                        <div className={styles.loading}>
                            <SkeletonText lines={4} />
                        </div>
                    )}
                    {asked && failed && (
                        <div className={styles.empty} role="alert">
                            <Icon icon={CloudOff} size="lg" />
                            <p>{t`Не вдалося завантажити сторінки довідки. Перевірте з'єднання з інтернетом.`}</p>
                            <Button variant="secondary" size="sm" icon={RotateCw} onClick={retry}>
                                {t`Спробувати ще раз`}
                            </Button>
                        </div>
                    )}
                    {nothing && (
                        <div className={styles.empty}>
                            <Icon icon={SearchX} size="lg" />
                            <p>{t`Нічого не знайдено. Спробуйте інші слова або коротший запит.`}</p>
                            <div className={styles.actions}>
                                <ButtonLink to="/help" variant="secondary" size="sm">
                                    {t`Зміст довідки`}
                                </ButtonLink>
                                <ButtonLink to="/requests/new" variant="secondary" size="sm">
                                    {t`Створити звернення`}
                                </ButtonLink>
                            </div>
                        </div>
                    )}
                </div>
                <p className={layout.visuallyHidden} aria-live="polite">
                    {announcement}
                </p>
            </div>
            {pages && !current && !permissions.isFetching && !roles.isFetching && (
                <Indexer pages={pages} locale={locale} onIndexed={setIndex} />
            )}
        </dialog>
    );
}
