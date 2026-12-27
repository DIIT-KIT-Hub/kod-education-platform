import { useLingui } from "@lingui/react/macro";
import { useIsFetching, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, CornerDownRight, MessageSquare, Minus, Pencil, Plus, Reply, RotateCw, Send, Trash2 } from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { isGone } from "@/shared/api/loadErrors";
import { useLocation } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { CommentSort, NewsCommentDto, NewsDiscussionDto, ReactionKind } from "@/shared/api/schema";
import { formatAgo, formatDateTime } from "@/shared/i18n/format";
import { scrollBehavior } from "@/shared/lib/motion";
import { useViewParams } from "@/shared/lib/viewParams";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Pagination } from "@/shared/ui/Pagination";
import { Select } from "@/shared/ui/Select";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { discussionQuery, newsApi, newsKeys } from "@/features/news/api/newsApi";
import { countLoadedReplies, findPath } from "@/features/news/lib/discussionTree";
import styles from "./Discussion.module.css";
import { ReactionBar } from "./ReactionBar";

/** The replies shown under a comment before "more replies". */
const visibleReplies = 5;

/** The deepest level drawn in place; deeper branches open on their own ("continue this thread"). */
const maxVisibleDepth = 6;

/** The same on a phone, where every level takes a step of the narrow screen from the text. */
const maxVisibleDepthOnPhone = 2;

/** The start of the anchor of a comment (`#comment-{id}`), which the links of notifications carry. */
const commentAnchor = "#comment-";

/** The longest comment (matches NewsComment.BodyMaxLength). */
const bodyMaxLength = 2000;

/** The orders of the threads. */
const sorts: readonly CommentSort[] = ["Oldest", "Newest", "Best"];

/**
 * What the discussion does with comments, shared by every comment of the tree.
 */
interface DiscussionActions {
    readonly articleId: string;
    readonly discussion: NewsDiscussionDto;
    readonly replyTo: string | null;
    readonly editing: string | null;
    /** The deepest level drawn in place on this screen. */
    readonly maxDepth: number;
    readonly setReplyTo: (id: string | null) => void;
    readonly setEditing: (id: string | null) => void;
    readonly react: (commentId: string | null, kind: ReactionKind) => Promise<void>;
    readonly comment: (parentId: string | null, body: string) => Promise<boolean>;
    readonly edit: (commentId: string, body: string) => Promise<boolean>;
    readonly remove: (commentId: string) => Promise<void>;
    readonly focus: (comment: NewsCommentDto) => void;
    /** Loads the next replies of a thread longer than one answer of the server. */
    readonly loadMore: (threadId: string) => void;
}

/**
 * The reactions and the comments of an article, like a forum thread: replies go under the very comment they answer,
 * branches are drawn with lines that fold them, long branches show the first replies and deep ones continue on their
 * own. Threads come in pages. Other readers' comments are not pushed: the discussion is read when the page opens, after
 * the reader's own change, when the tab comes back to the foreground, and with «Оновити».
 * @param props The article.
 * @returns The discussion.
 */
export function Discussion({ articleId }: { readonly articleId: string }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [params, setParams] = useViewParams();
    const page = Math.max(1, Number(params.get("comments")) || 1);
    // The discussion reads in the order it happened: a new comment comes after the last one, as in a thread.
    const sort = sorts.find((item) => item === params.get("sort")) ?? "Oldest";
    const { hash } = useLocation();
    // The comment a link leads to, and the reader's own reply in a thread too long for one answer.
    const linked = hash.startsWith(commentAnchor) ? hash.slice(commentAnchor.length) : null;
    const [own, setOwn] = useState<string | null>(null);
    const [parts, setParts] = useState<Readonly<Record<string, number>>>({});
    const wanted = [linked, own].filter((id) => id !== null);
    const discussion = useQuery(discussionQuery(articleId, { page, sort, parts, wanted }));
    const [replyTo, setReplyTo] = useState<string | null>(null);
    const [editing, setEditing] = useState<string | null>(null);
    // Measured once: turning the phone does not regroup the branches the reader is in. The styles keep six levels inside a
    // narrow window: there the fourth level and deeper ones move no further to the right.
    const [maxDepth] = useState(() => (window.matchMedia("(max-width: 767.98px)").matches ? maxVisibleDepthOnPhone : maxVisibleDepth));
    // The branch the reader opened on its own (null: all the comments). It holds for the address it was chosen at, so a
    // link to another comment decides again.
    const [chosen, setChosen] = useState<{ readonly hash: string; readonly id: string | null } | null>(null);
    const section = useRef<HTMLElement>(null);
    const thread = useRef<HTMLOListElement>(null);
    // After the reader's own comment: show the end of the thread where it is (the start, with the newest first).
    const showOwn = useRef<"first" | "last" | null>(null);

    const reload = () => queryClient.invalidateQueries({ queryKey: newsKeys.discussion(articleId) });
    const loaded = discussion.data !== undefined;

    // A link to a comment (a reply notification) scrolls to it once the discussion is there; :target marks it.
    useEffect(() => {
        if (loaded && hash.startsWith(commentAnchor)) {
            document.getElementById(hash.slice(1))?.scrollIntoView({ block: "center", behavior: scrollBehavior() });
        }
    }, [loaded, hash]);

    // The page with the reader's new comment is there: bring its thread into view.
    useEffect(() => {
        if (showOwn.current && discussion.data) {
            const own = showOwn.current === "last" ? thread.current?.lastElementChild : thread.current?.firstElementChild;
            showOwn.current = null;
            own?.scrollIntoView({ block: "center", behavior: scrollBehavior() });
        }
    }, [discussion.data]);

    /**
     * Runs a change and loads the discussion again.
     * @param change The call.
     * @returns Whether it succeeded.
     */
    async function run(change: () => Promise<unknown>): Promise<boolean> {
        try {
            await change();
            await reload();
            return true;
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
            return false;
        }
    }

    if (discussion.isPending) {
        return <SkeletonList rows={6} lines={3} nested />;
    }

    if (discussion.data === undefined || isGone(discussion.error)) {
        // The reason is a toast (the query cache); a reload that failed keeps the comments already shown.
        return null;
    }

    const data = discussion.data;
    const actions: DiscussionActions = {
        articleId,
        discussion: data,
        replyTo,
        editing,
        maxDepth,
        setReplyTo: (id) => {
            setEditing(null);
            setReplyTo(id);
        },
        setEditing: (id) => {
            setReplyTo(null);
            setEditing(id);
        },
        react: async (commentId, kind) => {
            await run(() => newsApi.react(articleId, commentId, kind));
        },
        comment: async (parentId, body) => {
            let created: string | null = null;
            const done = await run(async () => {
                created = (await newsApi.comment(articleId, parentId, body)).id;
            });
            if (done && parentId) {
                setReplyTo(null);

                // The newest reply stands at the end of a long thread, which may not be loaded yet.
                if (data.comments.some((thread) => thread.moreAfter !== null)) {
                    setOwn(created);
                }
            }

            // A new thread: the last page in the order of writing (the first one for the newest first).
            if (done && !parentId && sort !== "Best") {
                const last = sort === "Oldest" ? Math.max(1, Math.ceil((data.threadCount + 1) / data.pageSize)) : 1;
                showOwn.current = sort === "Oldest" ? "last" : "first";
                if (last !== page) {
                    const next = new URLSearchParams(params);
                    next.set("comments", String(last));
                    setParams(next, { replace: true, preventScrollReset: true });
                }
            }

            return done;
        },
        edit: async (commentId, body) => {
            const done = await run(() => newsApi.editComment(articleId, commentId, body));
            if (done) {
                setEditing(null);
            }

            return done;
        },
        remove: async (commentId) => {
            if (await confirm({ title: t`Видалити коментар?`, confirmText: t`Видалити`, danger: true })) {
                if (await run(() => newsApi.deleteComment(articleId, commentId))) {
                    toast(t`Коментар видалено`);
                }
            }
        },
        focus: (comment) => {
            setChosen({ hash, id: comment.id });
            section.current?.scrollIntoView({ behavior: scrollBehavior(), block: "start" });
        },
        loadMore: (threadId) => setParts({ ...parts, [threadId]: (data.loadedParts[threadId] ?? 0) + 1 }),
    };

    // The branch shown on its own: the reader's choice, else the one that holds the comment of the link when the list
    // would fold it away. It follows the reloads (its replies may change), and closes when it is gone.
    const branchId = chosen?.hash === hash ? chosen.id : linked && foldedBranchOf(data.comments, linked, maxDepth);
    const branchPath = branchId ? findPath(data.comments, branchId) : [];
    const branch = branchPath.at(-1) ?? null;
    const branchThread = branchPath[0];
    const commentCount = data.commentCount;

    return (
        <section ref={section} className={styles.discussion} aria-labelledby="discussion-title">
            <ReactionBar summary={data.reactions} canReact={data.canReact} onReact={(kind) => actions.react(null, kind)} />

            <header className={styles.header}>
                <h2 id="discussion-title" className={styles.title}>
                    {t`Коментарі`} <span className={styles.count}>{commentCount}</span>
                </h2>
                <div className={styles.headerActions}>
                    <Button variant="ghost" size="sm" icon={RotateCw} busy={discussion.isFetching} onClick={() => void reload()}>
                        {t`Оновити`}
                    </Button>
                    {data.threadCount > 1 && (
                        <Select
                            compact
                            aria-label={t`Порядок коментарів`}
                            value={sort}
                            onChange={(value) => {
                                const next = new URLSearchParams(params);
                                next.set("sort", value);
                                next.delete("comments");
                                setParams(next, { replace: true, preventScrollReset: true });
                            }}
                            options={[
                                { value: "Oldest", label: t`Старі` },
                                { value: "Newest", label: t`Нові` },
                                { value: "Best", label: t`Найкращі` },
                            ]}
                        />
                    )}
                </div>
            </header>

            {branch ? (
                <>
                    <Button variant="ghost" size="sm" icon={ArrowLeft} onClick={() => setChosen({ hash, id: null })}>
                        {t`До всіх коментарів`}
                    </Button>
                    <ol className={styles.thread}>
                        <CommentNode comment={branch} actions={actions} depthOffset={branch.depth} />
                    </ol>
                    {branch !== branchThread && branchThread && <MoreReplies thread={branchThread} actions={actions} />}
                </>
            ) : (
                <>
                    {data.comments.length === 0 && data.canComment && (
                        <p className={[layout.muted, layout.textSm].join(" ")}>{t`Коментарів ще немає. Напишіть перший.`}</p>
                    )}
                    <ol ref={thread} className={styles.thread}>
                        {data.comments.map((comment) => (
                            <CommentNode key={comment.id} comment={comment} actions={actions} depthOffset={0} />
                        ))}
                    </ol>
                    {data.threadCount > data.pageSize && (
                        <Pagination
                            page={data.page}
                            pageSize={data.pageSize}
                            totalCount={data.threadCount}
                            pageParam="comments"
                            pageSizes={null}
                        />
                    )}
                </>
            )}
            {data.canComment ? (
                <CommentForm
                    placeholder={t`Напишіть коментар…`}
                    label={t`Новий коментар`}
                    submitText={t`Надіслати`}
                    onSubmit={(body) => actions.comment(null, body)}
                />
            ) : (
                <p className={[layout.muted, layout.textSm].join(" ")}>
                    {data.canReact ? t`Коментарі до цієї новини вимкнено.` : t`Реакції та коментарі з'являться після публікації.`}
                </p>
            )}
        </section>
    );
}

/**
 * The branch to open on its own so that a comment shows: the list folds away what is too deep or beyond the first
 * replies.
 * @param comments The threads.
 * @param id The comment.
 * @param maxDepth The deepest level drawn in place.
 * @returns The comment to open the branch of, or null when the list shows the comment anyway.
 */
function foldedBranchOf(comments: readonly NewsCommentDto[], id: string, maxDepth: number): string | null {
    const path = findPath(comments, id);
    const parent = path.at(-2);
    // Whether the branch of the comment above (null: the start of a thread) shows the comment without "more replies".
    const inSight = (comment: NewsCommentDto, above: NewsCommentDto | undefined) =>
        !above || above.replies.indexOf(comment) < visibleReplies;
    if (!parent || (path.length - 1 <= maxDepth && path.every((comment, index) => inSight(comment, path[index - 1])))) {
        return null;
    }

    const comment = path.at(-1);
    return comment && inSight(comment, parent) ? parent.id : id;
}

/**
 * Props of {@link CommentNode}.
 */
interface CommentNodeProps {
    readonly comment: NewsCommentDto;
    readonly actions: DiscussionActions;
    /** The depth of the branch root when a branch is opened on its own. */
    readonly depthOffset: number;
}

/**
 * A comment with its branch: the avatar, a line down the branch (a click folds it), the text, the actions and the
 * replies.
 * @param props The props.
 * @returns The comment.
 */
function CommentNode({ comment, actions, depthOffset }: CommentNodeProps) {
    const { t } = useLingui();
    const [collapsed, setCollapsed] = useState(false);
    const [showAll, setShowAll] = useState(false);
    const depth = comment.depth - depthOffset;
    const replyCount = comment.replyCount;
    const authorName = comment.author.fullName;
    const parentName = comment.replyTo?.fullName ?? "";
    const hidden = comment.replies.length - visibleReplies;
    const replies = showAll ? comment.replies : comment.replies.slice(0, visibleReplies);
    const tooDeep = depth >= actions.maxDepth && comment.replies.length > 0;
    const canAnswer = actions.discussion.canComment && !comment.isDeleted;

    if (collapsed) {
        return (
            <li className={styles.node}>
                <button type="button" className={styles.collapsed} onClick={() => setCollapsed(false)} aria-expanded={false}>
                    <span className={styles.toggle}>
                        <Plus aria-hidden="true" />
                    </span>
                    <span className={layout.strong}>{comment.isDeleted ? t`Коментар видалено.` : authorName}</span>
                    <span className={styles.meta}>· {formatAgo(comment.createdAt)}</span>
                    {replyCount > 0 && <span className={styles.meta}>· {t`відповідей: ${replyCount}`}</span>}
                </button>
            </li>
        );
    }

    return (
        <li className={styles.node}>
            <article
                id={`comment-${comment.id}`}
                className={styles.comment}
                aria-label={comment.isDeleted ? t`Коментар видалено.` : t`Коментар: ${authorName}`}
            >
                <div className={styles.rail}>
                    <Avatar name={authorName} photoId={comment.author.photoId} size={depth === 0 ? "md" : "sm"} decorative />
                    {(comment.replies.length > 0 || actions.replyTo === comment.id) && (
                        <button
                            type="button"
                            className={styles.line}
                            title={t`Згорнути гілку`}
                            aria-label={t`Згорнути гілку`}
                            aria-expanded
                            onClick={() => setCollapsed(true)}
                        >
                            <span className={styles.lineMark} aria-hidden="true">
                                <Minus />
                            </span>
                        </button>
                    )}
                </div>

                <div className={styles.body}>
                    <header className={styles.commentHeader}>
                        <span className={layout.strong}>{comment.isDeleted ? t`[видалено]` : authorName}</span>
                        <time className={styles.meta} dateTime={comment.createdAt} title={formatDateTime(comment.createdAt)}>
                            {formatAgo(comment.createdAt)}
                        </time>
                        {comment.editedAt && (
                            <span className={styles.meta} title={formatDateTime(comment.editedAt)}>
                                {t`(змінено)`}
                            </span>
                        )}
                    </header>
                    {comment.replyTo && (
                        <span className={styles.replyTo}>
                            <CornerDownRight aria-hidden="true" />
                            {t`відповідь на коментар: ${parentName}`}
                        </span>
                    )}

                    {comment.isDeleted ? (
                        <p className={[styles.text, layout.muted].join(" ")}>{t`Коментар видалено.`}</p>
                    ) : actions.editing === comment.id ? (
                        <CommentForm
                            initial={comment.body}
                            label={t`Текст коментаря`}
                            submitText={t`Зберегти`}
                            onSubmit={(body) => actions.edit(comment.id, body)}
                            onCancel={() => actions.setEditing(null)}
                        />
                    ) : (
                        <>
                            <p className={styles.text}>{comment.body}</p>
                            <div className={styles.actions}>
                                <ReactionBar
                                    compact
                                    summary={comment.reactions}
                                    canReact={actions.discussion.canReact}
                                    onReact={(kind) => actions.react(comment.id, kind)}
                                />
                                {canAnswer && (
                                    <CommentAction
                                        icon={<Reply />}
                                        onClick={() => actions.setReplyTo(actions.replyTo === comment.id ? null : comment.id)}
                                    >
                                        {t`Відповісти`}
                                    </CommentAction>
                                )}
                                {comment.canEdit && (
                                    <CommentAction icon={<Pencil />} onClick={() => actions.setEditing(comment.id)}>
                                        {t`Змінити`}
                                    </CommentAction>
                                )}
                                {comment.canDelete && (
                                    <CommentAction icon={<Trash2 />} onClick={() => void actions.remove(comment.id)}>
                                        {t`Видалити`}
                                    </CommentAction>
                                )}
                            </div>
                        </>
                    )}

                    {actions.replyTo === comment.id && (
                        <CommentForm
                            label={t`Відповідь на коментар`}
                            placeholder={t`Ваша відповідь…`}
                            submitText={t`Відповісти`}
                            autoFocus
                            onSubmit={(body) => actions.comment(comment.id, body)}
                            onCancel={() => actions.setReplyTo(null)}
                        />
                    )}

                    {tooDeep ? (
                        <button type="button" className={styles.more} onClick={() => actions.focus(comment)}>
                            <MessageSquare aria-hidden="true" />
                            {t`Продовжити гілку (${replyCount}) →`}
                        </button>
                    ) : (
                        comment.replies.length > 0 && (
                            <ol className={styles.replies}>
                                {replies.map((reply) => (
                                    <CommentNode key={reply.id} comment={reply} actions={actions} depthOffset={depthOffset} />
                                ))}
                                {!showAll && hidden > 0 && (
                                    <li>
                                        <button type="button" className={styles.more} onClick={() => setShowAll(true)}>
                                            <Plus aria-hidden="true" />
                                            {t`Ще відповідей: ${hidden}`}
                                        </button>
                                    </li>
                                )}
                            </ol>
                        )
                    )}
                    {(showAll || hidden <= 0) && <MoreReplies thread={comment} actions={actions} />}
                </div>
            </article>
        </li>
    );
}

/**
 * Loads the next replies of a thread longer than one answer of the server; nothing under a thread that is whole.
 * @param props The start of the thread and the actions.
 * @returns The button.
 */
function MoreReplies({ thread, actions }: { readonly thread: NewsCommentDto; readonly actions: DiscussionActions }) {
    const { t } = useLingui();
    // Asked here, not passed down: every return to the tab loads the discussion, and all its comments would render twice.
    const loading = useIsFetching({ queryKey: newsKeys.discussion(actions.articleId) }) > 0;
    if (thread.moreAfter === null) {
        return null;
    }

    const remaining = Math.max(1, thread.replyCount - countLoadedReplies(thread));
    return (
        <button type="button" className={styles.more} disabled={loading} onClick={() => actions.loadMore(thread.id)}>
            <Plus aria-hidden="true" />
            {t`Завантажити ще відповіді цього обговорення: ${remaining}`}
        </button>
    );
}

/**
 * A small text button under a comment.
 * @param props The icon, the label and the action.
 * @returns The button.
 */
function CommentAction({
    icon,
    children,
    onClick,
}: {
    readonly icon: ReactNode;
    readonly children: ReactNode;
    readonly onClick: () => void;
}) {
    return (
        <button type="button" className={styles.action} onClick={onClick}>
            {icon}
            {children}
        </button>
    );
}

/**
 * Props of {@link CommentForm}.
 */
interface CommentFormProps {
    readonly label: string;
    readonly submitText: string;
    readonly onSubmit: (body: string) => Promise<boolean>;
    readonly onCancel?: () => void;
    readonly initial?: string;
    readonly placeholder?: string;
    readonly autoFocus?: boolean;
}

/**
 * The text of a new comment, a reply or an edit; Ctrl+Enter sends it.
 * @param props The props.
 * @returns The form.
 */
function CommentForm({ label, submitText, onSubmit, onCancel, initial = "", placeholder, autoFocus }: CommentFormProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [text, setText] = useState(initial);
    const [busy, setBusy] = useState(false);

    /**
     * Sends the text and clears the form when it was accepted.
     */
    async function send(): Promise<void> {
        if (!text.trim() || busy) {
            return;
        }

        setBusy(true);
        if (await onSubmit(text.trim())) {
            setText("");
        }

        setBusy(false);
    }

    return (
        <form
            className={styles.form}
            onSubmit={(event) => {
                event.preventDefault();
                void send();
            }}
        >
            {!onCancel && <Avatar name={user.fullName} photoId={user.photoId} decorative />}
            <div className={styles.formBody}>
                <Textarea
                    className={styles.input}
                    rows={2}
                    maxLength={bodyMaxLength}
                    value={text}
                    placeholder={placeholder}
                    aria-label={label}
                    autoFocus={autoFocus}
                    onChange={(event) => setText(event.target.value)}
                    onKeyDown={(event) => {
                        if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) {
                            event.preventDefault();
                            void send();
                        } else if (event.key === "Escape" && onCancel) {
                            onCancel();
                        }
                    }}
                />
                <div className={styles.formActions}>
                    {onCancel && (
                        <Button variant="ghost" size="sm" onClick={onCancel}>
                            {t`Скасувати`}
                        </Button>
                    )}
                    <Button type="submit" size="sm" icon={Send} busy={busy} disabled={!text.trim()}>
                        {submitText}
                    </Button>
                </div>
            </div>
        </form>
    );
}
