import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { CircleAlert, Ellipsis, FileText, Forward, Pencil, RotateCcw, SmilePlus, Trash2 } from "lucide-react";
import { useLayoutEffect, useRef, useState, type MouseEvent } from "react";
import { describeError } from "@/shared/api/problem";
import type { ReactionKind } from "@/shared/api/schema";
import { reactions } from "@/shared/i18n/display";
import { formatClock, formatDateTime } from "@/shared/i18n/format";
import { shiftInside } from "@/shared/lib/keepInWindow";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { confirm, confirmWithOption } from "@/shared/ui/ConfirmHost";
import { Icon } from "@/shared/ui/Icon";
import { Spinner } from "@/shared/ui/Spinner";
import { toast } from "@/shared/ui/Toast";
import { chatApi, chatKeys, receiveMessage, type ChatMessage } from "@/features/chats/api/chatsApi";
import { eventText, shortName } from "@/features/chats/lib/display";
import { discardDraft, sendDraft } from "@/features/chats/lib/send";
import { Attachments } from "./Attachments";
import styles from "./chats.module.css";
import { Composer } from "./Composer";
import { ForwardDialog } from "./ForwardDialog";

/** The room, in pixels, the picker of reactions needs between itself and the row of actions it opens above. */
const pickerGap = 8;

/**
 * Where a message sits in a virtualized list: its row is measured as it is shown and told to assistive technology as
 * the item it is among all the rows, shown or not.
 */
export interface MessageRow {
    /** Measures the row's element (the virtualizer's ref callback). */
    readonly measure: (element: HTMLLIElement | null) => void;
    /** The row's index (read back by the virtualizer from `data-index`). */
    readonly index: number;
    /** The row's place in the list, from 1. */
    readonly position: number;
    /** The number of rows in the list. */
    readonly size: number;
}

/**
 * Props of {@link MessageItem}.
 */
export interface MessageItemProps {
    /** The message. */
    readonly message: ChatMessage;
    /** The current user. */
    readonly me: string;
    /** Whether it follows a message of the same author closely (no avatar and name then). */
    readonly compact: boolean;
    /** Whether the name of the author is shown (group chats). */
    readonly showAuthor: boolean;
    /** Shows "seen" under the message (the other person of a one-to-one chat has read it). */
    readonly seen: boolean;
    /** Whether the message is being edited. */
    readonly editing: boolean;
    /** Starts or stops editing the message. */
    readonly onEditing: (editing: boolean) => void;
    /** Whether the actions of the message are open on a touch screen (a mouse shows them by hovering). */
    readonly active: boolean;
    /** Opens or closes the actions on a touch screen (the list keeps one message open at a time). */
    readonly onActive: (active: boolean) => void;
    /** The label of the check box that deletes an own message for the others too. */
    readonly everyoneLabel: string;
    /** Whether the message has just arrived (it fades in; one shown again by scrolling does not). */
    readonly fresh?: boolean;
    /** Where the message sits in a virtualized list, when it is in one. */
    readonly row?: MessageRow;
}

/**
 * One message of a conversation: the author's own on the right, others' on the left with their photo, system notes in
 * the middle. The text is the HTML sanitized by the server. Hovering or focusing shows the actions: a reaction for
 * everyone, forwarding to another chat, editing for the author (not of a forwarded message), and deleting: anyone's
 * message for oneself, an own one also for everyone. A forwarded message names its original author. A message that
 * could not be sent offers "send again". On a touch screen the actions stay hidden until the message or its three-dots
 * button is tapped; they open as a row of the message itself, so the list measures it like any other change of height.
 * @param props The props.
 * @returns The message.
 */
export function MessageItem({
    message,
    me,
    compact,
    showAuthor,
    seen,
    editing,
    onEditing,
    active,
    onActive,
    everyoneLabel,
    fresh,
    row,
}: MessageItemProps) {
    const { t, i18n } = useLingui();
    const queryClient = useQueryClient();
    const [picking, setPicking] = useState(false);
    const picker = useRef<HTMLDivElement>(null);
    const [forwarding, setForwarding] = useState(false);
    const mine = message.author.id === me;

    // The picker is laid out from the row of actions, above it. Beside a message as wide as the list it would reach
    // past the list's edge and above the first message in sight past its top, where the list cuts it: it is moved back
    // inside, and opens under the actions when there is no room above them. Its own size is read, not its box: it grows
    // as it appears.
    useLayoutEffect(() => {
        const panel = picker.current;
        const row = panel?.parentElement;
        const list = panel?.closest<HTMLElement>("[role='log']");
        if (!picking || !panel || !row || !list || panel.offsetWidth === 0) {
            return;
        }

        const [around, frame] = [row.getBoundingClientRect(), list.getBoundingClientRect()];
        const from = frame.left + list.clientLeft;
        const left = around.left + row.clientLeft + panel.offsetLeft;
        const shift = shiftInside(left, panel.offsetWidth, from, from + list.clientWidth);
        panel.style.translate = shift === 0 ? "" : `${shift}px 0`;
        panel.toggleAttribute("data-below", around.top - panel.offsetHeight - pickerGap < frame.top + list.clientTop);
    }, [picking]);

    if (message.kind === "System") {
        return (
            <li className={styles.system} ref={row?.measure} data-index={row?.index} aria-posinset={row?.position} aria-setsize={row?.size}>
                <span>{eventText(message.event, message.author, message.text)}</span>
                <time dateTime={message.createdAt}>{formatClock(message.createdAt)}</time>
            </li>
        );
    }

    /**
     * Opens or closes the actions on a touch screen; the reactions are folded either way.
     * @param open Whether the actions are shown.
     */
    function showActions(open: boolean): void {
        setPicking(false);
        onActive(open);
    }

    /**
     * Opens or closes the actions by a tap on the message, unless the tap was meant for something in it: a link, a file,
     * a photo or the text the user is selecting.
     * @param event The click.
     */
    function tap(event: MouseEvent<HTMLDivElement>): void {
        const selection = window.getSelection();
        const selecting = selection !== null && !selection.isCollapsed && event.currentTarget.contains(selection.anchorNode);
        if (!selecting && !(event.target as Element).closest("a, button, img")) {
            showActions(!active);
        }
    }

    /**
     * Sets or removes the user's reaction.
     * @param kind The emotion.
     */
    function react(kind: ReactionKind): void {
        showActions(false);
        chatApi
            .react(message.chatId, message.id, kind)
            .then((updated) => receiveMessage(queryClient, updated))
            .catch((error: unknown) => toast(describeError(error, t`Не вдалося додати реакцію. Спробуйте ще раз.`), { tone: "error" }));
    }

    /**
     * Deletes the message after a confirmation: an own message for everyone (the check box, ticked at first) or only for
     * the user, someone else's message or a deleted placeholder only for the user.
     */
    async function remove(): Promise<void> {
        showActions(false);
        if (mine && !message.isDeleted) {
            const forEveryone = await confirmWithOption({
                title: t`Видалити повідомлення?`,
                confirmText: t`Видалити`,
                danger: true,
                option: { label: everyoneLabel, hint: t`Повідомлення та його файли зникнуть в усіх учасників чату.`, checked: true },
            });
            if (forEveryone === null) {
                return;
            }

            if (forEveryone) {
                await chatApi
                    .remove(message.chatId, message.id)
                    .catch((error: unknown) =>
                        toast(describeError(error, t`Не вдалося видалити повідомлення. Спробуйте ще раз.`), { tone: "error" }),
                    );
                return;
            }
        } else {
            const confirmed = await confirm({
                title: t`Видалити повідомлення?`,
                text: t`Повідомлення зникне лише у Вас, інші учасники чату й надалі його бачитимуть.`,
                confirmText: t`Видалити`,
                danger: true,
            });
            if (!confirmed) {
                return;
            }
        }

        try {
            receiveMessage(queryClient, await chatApi.hide(message.chatId, message.id));
            void queryClient.invalidateQueries({ queryKey: chatKeys.list });
        } catch (error) {
            toast(describeError(error, t`Не вдалося видалити повідомлення. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Sends a failed message again with its client identifier (the server keeps it once).
     */
    function retry(): void {
        const files = message.pending?.files ?? [];
        void sendDraft(queryClient, message.chatId, message.author, {
            clientId: message.clientId ?? crypto.randomUUID(),
            body: message.body,
            text: message.text,
            files,
        }).catch((error: unknown) => toast(describeError(error, t`Повідомлення не надіслано. Спробуйте ще раз.`), { tone: "error" }));
    }

    const actionable = !message.pending;
    const live = !message.isDeleted;
    return (
        <li
            className={styles.message}
            ref={row?.measure}
            data-index={row?.index}
            aria-posinset={row?.position}
            aria-setsize={row?.size}
            data-mine={mine ? "" : undefined}
            data-compact={compact ? "" : undefined}
            data-active={active ? "" : undefined}
            data-fresh={fresh ? "" : undefined}
            onMouseLeave={() => setPicking(false)}
        >
            {!mine && (
                <span className={styles.messageAvatar}>
                    {!compact && <Avatar name={message.author.fullName} photoId={message.author.photoId} size="sm" decorative />}
                </span>
            )}

            <div className={styles.messageBody}>
                {showAuthor && !compact && !mine && <span className={styles.author}>{shortName(message.author.fullName)}</span>}

                {editing ? (
                    <Composer
                        chatId={message.chatId}
                        editing={{
                            html: message.body,
                            save: async (html) => {
                                receiveMessage(queryClient, await chatApi.edit(message.chatId, message.id, html));
                                onEditing(false);
                            },
                            cancel: () => onEditing(false),
                        }}
                    />
                ) : (
                    // A tap is a shortcut for fingers: the keyboard and assistive technology use the three-dots button.
                    // eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-static-element-interactions -- see above
                    <div
                        className={styles.bubble}
                        onClick={actionable ? tap : undefined}
                        data-deleted={message.isDeleted ? "" : undefined}
                        data-failed={message.pending?.failed ? "" : undefined}
                    >
                        {message.isDeleted ? (
                            <span className={styles.deleted}>{t`Повідомлення видалено`}</span>
                        ) : (
                            <>
                                {message.forwardedFrom && (
                                    <span className={styles.forwarded}>
                                        <Icon icon={Forward} size="sm" />
                                        {t`Переслано від: ${shortName(message.forwardedFrom.fullName)}`}
                                    </span>
                                )}
                                {message.body && (
                                    // The server sanitized the HTML (text formatting and safe links only).
                                    <div className={styles.text} dangerouslySetInnerHTML={{ __html: message.body }} />
                                )}
                                <Attachments items={message.attachments} />
                                {message.pending && message.pending.files.length > 0 && (
                                    <ul className={styles.files}>
                                        {message.pending.files.map((file, index) => (
                                            <li key={`${file.name}-${index}`} className={styles.file}>
                                                <span className={styles.fileIcon}>
                                                    <Icon icon={FileText} />
                                                </span>
                                                <span className={styles.fileName}>{file.name}</span>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </>
                        )}
                    </div>
                )}

                {message.reactions.length > 0 && !message.isDeleted && (
                    <div className={styles.reactions}>
                        {message.reactions.map((reaction) => {
                            const meta = reactions.find((r) => r.kind === reaction.kind);
                            const pressed = reaction.userIds.includes(me);
                            const name = meta ? i18n._(meta.name) : reaction.kind;
                            return (
                                <button
                                    key={reaction.kind}
                                    type="button"
                                    className={styles.reaction}
                                    aria-pressed={pressed}
                                    title={name}
                                    onClick={() => react(reaction.kind)}
                                >
                                    <span aria-hidden="true">{meta?.emoji}</span>
                                    <span className={layout.visuallyHidden}>{name}:</span> {reaction.userIds.length}
                                </button>
                            );
                        })}
                    </div>
                )}

                <div className={styles.meta}>
                    {message.pending ? (
                        message.pending.failed ? (
                            <span className={styles.failed}>
                                <Icon icon={CircleAlert} size="sm" />
                                {t`Не надіслано`}
                                <button type="button" className={styles.metaButton} onClick={retry}>
                                    <Icon icon={RotateCcw} size="sm" />
                                    {t`Надіслати ще раз`}
                                </button>
                                <button
                                    type="button"
                                    className={styles.metaButton}
                                    onClick={() => discardDraft(queryClient, message.chatId, message.clientId ?? "")}
                                >
                                    {t`Прибрати`}
                                </button>
                            </span>
                        ) : (
                            <span className={styles.sending}>
                                <Spinner />
                                {t`Надсилання…`}
                            </span>
                        )
                    ) : (
                        <>
                            <time dateTime={message.createdAt} title={formatDateTime(message.createdAt)}>
                                {formatClock(message.createdAt)}
                            </time>
                            {message.editedAt && !message.isDeleted && <span>{t`змінено`}</span>}
                            {seen && <span className={styles.seen}>{t`Переглянуто`}</span>}
                        </>
                    )}
                </div>
            </div>

            {actionable && !editing && (
                <button
                    type="button"
                    className={styles.more}
                    aria-label={t`Дії з повідомленням`}
                    aria-expanded={active}
                    onClick={() => showActions(!active)}
                >
                    <Icon icon={Ellipsis} />
                </button>
            )}

            {actionable && !editing && (
                <div className={styles.actions}>
                    {live && (
                        <button
                            type="button"
                            className={styles.action}
                            aria-label={t`Реакція`}
                            title={t`Реакція`}
                            aria-expanded={picking}
                            onClick={() => setPicking(!picking)}
                        >
                            <Icon icon={SmilePlus} size="sm" />
                        </button>
                    )}
                    {live && (
                        <button
                            type="button"
                            className={styles.action}
                            aria-label={t`Переслати`}
                            title={t`Переслати`}
                            onClick={() => {
                                showActions(false);
                                setForwarding(true);
                            }}
                        >
                            <Icon icon={Forward} size="sm" />
                        </button>
                    )}
                    {mine && live && !message.forwardedFrom && (
                        <button
                            type="button"
                            className={styles.action}
                            aria-label={t`Змінити`}
                            title={t`Змінити`}
                            onClick={() => {
                                showActions(false);
                                onEditing(true);
                            }}
                        >
                            <Icon icon={Pencil} size="sm" />
                        </button>
                    )}
                    <button
                        type="button"
                        className={styles.action}
                        aria-label={t`Видалити`}
                        title={t`Видалити`}
                        onClick={() => void remove()}
                    >
                        <Icon icon={Trash2} size="sm" />
                    </button>
                    {picking && (
                        <div ref={picker} className={styles.picker} role="group" aria-label={t`Реакції`}>
                            {reactions.map((reaction) => (
                                <button
                                    key={reaction.kind}
                                    type="button"
                                    className={styles.pickerItem}
                                    title={i18n._(reaction.name)}
                                    aria-label={i18n._(reaction.name)}
                                    onClick={() => react(reaction.kind)}
                                >
                                    {reaction.emoji}
                                </button>
                            ))}
                        </div>
                    )}
                </div>
            )}

            {forwarding && <ForwardDialog open onClose={() => setForwarding(false)} chatId={message.chatId} messageIds={[message.id]} />}
        </li>
    );
}
