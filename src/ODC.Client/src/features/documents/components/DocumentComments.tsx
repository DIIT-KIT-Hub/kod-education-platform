import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Pencil, RotateCw, Send, Trash2 } from "lucide-react";
import { useEffect, useState } from "react";
import { isGone } from "@/shared/api/loadErrors";
import { useLocation } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { DocumentCommentDto } from "@/shared/api/schema";
import { formatAgo, formatDateTime } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Field } from "@/shared/ui/Field";
import { Pagination } from "@/shared/ui/Pagination";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { documentCardApi, documentCardKeys, documentCommentsQuery } from "@/features/documents/api/documentCardApi";
import styles from "./DocumentCard.module.css";

/** The view parameter of the page of the comments. */
const pageParam = "comments";

/** The start of the anchor of a comment (`#comment-{id}`), which the links of notifications carry. */
const commentAnchor = "#comment-";

/** The longest comment (matches DocumentComment.BodyMaxLength). */
const bodyMaxLength = 2000;

/**
 * The comments of a document, the newest first. A new one shows at once, pale until the server has it. Nothing is pushed:
 * the list is read when the page opens, after the reader's own change, when the tab comes back to the foreground, with
 * «Оновити» and when a notification about the document arrives.
 * @param props The document.
 * @returns The card; nothing for a document that has no comments and takes none (a draft, an archived one).
 */
export function DocumentComments({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const queryClient = useQueryClient();
    const { hash } = useLocation();
    const [params, setParams] = useViewParams();
    const page = Math.max(1, Math.trunc(Number(params.get(pageParam))) || 1);
    const comments = useQuery(documentCommentsQuery(documentId, page));
    const [draft, setDraft] = useState("");
    const [editing, setEditing] = useState<string | null>(null);
    const loaded = comments.data !== undefined;
    const reload = () => queryClient.invalidateQueries({ queryKey: documentCardKeys.comments(documentId) });

    const adding = useMutation({
        mutationFn: (body: string) => documentCardApi.comment(documentId, body),
        onSuccess: reload,
        onError: (failure, body) => {
            // The text comes back to the field, unless another one is being written there already.
            setDraft((current) => current || body);
            toast(describeError(failure, t`Не вдалося додати коментар. Спробуйте ще раз.`), { tone: "error" });
        },
    });

    // The link of a notification: bring its comment into view once the list is there; :target marks it.
    useEffect(() => {
        if (loaded && hash.startsWith(commentAnchor)) {
            document.getElementById(hash.slice(1))?.scrollIntoView({ block: "center" });
        }
    }, [loaded, hash]);

    if (comments.isPending) {
        return (
            <Card title={t`Коментарі`}>
                <SkeletonList rows={3} />
            </Card>
        );
    }

    // The reason of a failure is a toast (the query cache); a reload that failed keeps the comments already shown.
    const data = comments.data;
    if (data === undefined || isGone(comments.error) || (data.comments.totalCount === 0 && !data.canWrite)) {
        return null;
    }

    const { canWrite, comments: list } = data;

    /**
     * Shows the new comment at the head of the first page and sends it.
     * @param body The text.
     */
    function add(body: string): void {
        setDraft("");
        if (page !== 1) {
            const next = new URLSearchParams(params);
            next.delete(pageParam);
            setParams(next, { replace: true });
        }

        adding.mutate(body);
    }

    /**
     * Saves the changed text of a comment.
     * @param commentId The comment.
     * @param body The text.
     */
    async function edit(commentId: string, body: string): Promise<void> {
        try {
            await documentCardApi.editComment(documentId, commentId, body);
            // The form stays until the list is read again: the former text would show for a moment otherwise.
            await reload();
            setEditing((current) => (current === commentId ? null : current));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити коментар. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes a comment once the person confirms it.
     * @param commentId The comment.
     */
    async function remove(commentId: string): Promise<void> {
        if (!(await confirm({ title: t`Видалити коментар?`, confirmText: t`Видалити`, danger: true }))) {
            return;
        }

        try {
            await documentCardApi.deleteComment(documentId, commentId);
            toast(t`Коментар видалено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити коментар. Спробуйте ще раз.`), { tone: "error" });
        }

        await reload();
    }

    return (
        <Card
            title={t`Коментарі`}
            subtitle={
                canWrite
                    ? t`Коментарі бачать усі, хто має доступ до документа. Учасники маршруту бачать лише ті, що написані після того, як їх додали.`
                    : t`Нові коментарі можна писати лише до надісланого документа, який не в архіві.`
            }
            actions={
                <Button variant="ghost" size="sm" icon={RotateCw} busy={comments.isFetching} onClick={() => void reload()}>
                    {t`Оновити`}
                </Button>
            }
        >
            {canWrite && (
                <CommentForm
                    label={t`Новий коментар`}
                    submitText={t`Надіслати`}
                    text={draft}
                    onText={setDraft}
                    busy={adding.isPending}
                    onSubmit={add}
                />
            )}
            {list.totalCount === 0 && !adding.isPending && (
                <p className={[layout.muted, layout.textSm].join(" ")}>{t`Коментарів ще немає. Напишіть перший.`}</p>
            )}
            <ol className={styles.comments}>
                {adding.isPending && page === 1 && (
                    <li className={[styles.comment, styles.pending].join(" ")}>
                        <Avatar name={user.fullName} photoId={user.photoId} decorative />
                        <div className={styles.body}>
                            <header className={styles.header}>
                                <span className={layout.strong}>{user.fullName}</span>
                                <span className={styles.meta} role="status">
                                    {t`Надсилання…`}
                                </span>
                            </header>
                            <p className={styles.text}>{adding.variables}</p>
                        </div>
                    </li>
                )}
                {list.items.map((comment) => (
                    <CommentItem
                        key={comment.id}
                        comment={comment}
                        editing={editing === comment.id}
                        onEditing={(value) => setEditing(value ? comment.id : null)}
                        onEdit={(body) => edit(comment.id, body)}
                        onRemove={() => void remove(comment.id)}
                    />
                ))}
            </ol>
            {list.totalCount > list.pageSize && (
                <Pagination page={list.page} pageSize={list.pageSize} totalCount={list.totalCount} pageParam={pageParam} pageSizes={null} />
            )}
        </Card>
    );
}

/**
 * Props of {@link CommentItem}.
 */
interface CommentItemProps {
    /** The comment. */
    readonly comment: DocumentCommentDto;
    /** Whether its text is being changed. */
    readonly editing: boolean;
    /** Begins or ends the change. */
    readonly onEditing: (editing: boolean) => void;
    /** Saves the changed text. */
    readonly onEdit: (body: string) => Promise<void>;
    /** Deletes the comment. */
    readonly onRemove: () => void;
}

/**
 * A comment: who wrote it, when, the text and what the reader may do with it.
 * @param props The props.
 * @returns The comment.
 */
function CommentItem({ comment, editing, onEditing, onEdit, onRemove }: CommentItemProps) {
    const { t } = useLingui();
    const name = comment.author.fullName;
    const deleted = comment.deletedAt !== null;

    return (
        <li id={`comment-${comment.id}`} className={styles.comment}>
            <Avatar name={name} photoId={comment.author.photoId} decorative />
            <div className={styles.body}>
                <header className={styles.header}>
                    <span className={layout.strong}>{name}</span>
                    {comment.position && <span className={styles.meta}>{comment.position}</span>}
                    <time className={styles.meta} dateTime={comment.createdAt} title={formatDateTime(comment.createdAt)}>
                        {formatAgo(comment.createdAt)}
                    </time>
                    {comment.editedAt && !deleted && (
                        <span className={styles.meta} title={formatDateTime(comment.editedAt)}>
                            {t`(змінено)`}
                        </span>
                    )}
                </header>
                {deleted ? (
                    <p className={[styles.text, layout.muted].join(" ")}>{t`Коментар видалено.`}</p>
                ) : editing ? (
                    <EditForm initial={comment.body ?? ""} onSubmit={onEdit} onCancel={() => onEditing(false)} />
                ) : (
                    <p className={styles.text}>{comment.body}</p>
                )}
                {!editing && (comment.canEdit || comment.canDelete) && (
                    <div className={styles.actions}>
                        {comment.canEdit && (
                            <Button variant="ghost" size="sm" icon={Pencil} onClick={() => onEditing(true)}>
                                {t`Змінити`}
                            </Button>
                        )}
                        {comment.canDelete && (
                            <Button variant="ghost" size="sm" icon={Trash2} onClick={onRemove}>
                                {t`Видалити`}
                            </Button>
                        )}
                    </div>
                )}
            </div>
        </li>
    );
}

/**
 * Props of {@link EditForm}.
 */
interface EditFormProps {
    /** The text as it is. */
    readonly initial: string;
    /** Saves the changed text. */
    readonly onSubmit: (body: string) => Promise<void>;
    /** Leaves the text as it was. */
    readonly onCancel: () => void;
}

/**
 * The text of a comment being changed.
 * @param props The props.
 * @returns The form.
 */
function EditForm({ initial, onSubmit, onCancel }: EditFormProps) {
    const { t } = useLingui();
    const [text, setText] = useState(initial);
    const [busy, setBusy] = useState(false);

    return (
        <CommentForm
            label={t`Текст коментаря`}
            submitText={t`Зберегти`}
            text={text}
            onText={setText}
            busy={busy}
            autoFocus
            onCancel={onCancel}
            onSubmit={(body) => {
                setBusy(true);
                void onSubmit(body).finally(() => setBusy(false));
            }}
        />
    );
}

/**
 * Props of {@link CommentForm}.
 */
interface CommentFormProps {
    /** The label of the field. */
    readonly label: string;
    /** The label of the button that sends. */
    readonly submitText: string;
    /** The text. */
    readonly text: string;
    /** Called with the changed text. */
    readonly onText: (text: string) => void;
    /** Whether the text is being sent. */
    readonly busy: boolean;
    /** Sends the trimmed text. */
    readonly onSubmit: (body: string) => void;
    /** Leaves the form (Escape too). */
    readonly onCancel?: () => void;
    /** Focuses the field when it appears. */
    readonly autoFocus?: boolean;
}

/**
 * The text of a new comment or of an edit with a counter of characters; Ctrl+Enter sends it.
 * @param props The props.
 * @returns The form.
 */
function CommentForm({ label, submitText, text, onText, busy, onSubmit, onCancel, autoFocus }: CommentFormProps) {
    const { t } = useLingui();
    const length = text.length;

    /**
     * Sends the text when there is one.
     */
    function send(): void {
        if (text.trim() && !busy) {
            onSubmit(text.trim());
        }
    }

    return (
        <form
            className={styles.form}
            onSubmit={(event) => {
                event.preventDefault();
                send();
            }}
        >
            <Field label={label}>
                {(ids) => (
                    <Textarea
                        {...ids}
                        className={styles.input}
                        rows={2}
                        maxLength={bodyMaxLength}
                        value={text}
                        autoFocus={autoFocus}
                        onChange={(event) => onText(event.target.value)}
                        onKeyDown={(event) => {
                            if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) {
                                event.preventDefault();
                                send();
                            } else if (event.key === "Escape" && onCancel) {
                                onCancel();
                            }
                        }}
                    />
                )}
            </Field>
            <div className={styles.formActions}>
                <span className={styles.counter}>{t`${length} із ${bodyMaxLength} символів`}</span>
                {onCancel && (
                    <Button variant="ghost" size="sm" onClick={onCancel}>
                        {t`Скасувати`}
                    </Button>
                )}
                <Button type="submit" size="sm" icon={Send} busy={busy} disabled={!text.trim()}>
                    {submitText}
                </Button>
            </div>
        </form>
    );
}
