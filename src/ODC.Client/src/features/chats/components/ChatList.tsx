import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { MessagesSquare, SquarePen } from "lucide-react";
import { useState } from "react";
import { NavLink } from "react-router";
import { formatShortMoment } from "@/shared/i18n/format";
import { isElsewhere } from "@/shared/api/organization";
import { useCurrentUser, useOrganization, useOrganizationNames } from "@/shared/session/session";
import { Button } from "@/shared/ui/Button";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SearchInput } from "@/shared/ui/SearchInput";
import { chatsQuery } from "@/features/chats/api/chatsApi";
import { chatTitle, previewText } from "@/features/chats/lib/display";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { ChatAvatar } from "./ChatAvatar";
import styles from "./chats.module.css";

/**
 * Props of {@link ChatList}.
 */
export interface ChatListProps {
    /** Opens the dialog of a new chat. */
    readonly onNew: () => void;
    /** Whether a conversation is open beside the list: its title is the heading of the page then. */
    readonly open: boolean;
}

/**
 * The chats of the user, the most recently active first, with the newest message and the number of unread ones; the
 * search filters them by name.
 * @param props The props.
 * @returns The list.
 */
export function ChatList({ onNew, open }: ChatListProps) {
    const { t } = useLingui();
    const me = useCurrentUser().id;
    const organization = useOrganization();
    const nameOf = useOrganizationNames();
    const { data, error, isPending } = useQuery(chatsQuery);
    const [filter, setFilter] = useState("");

    const chats = (data ?? []).map((chat) => ({ chat, title: chatTitle(chat, me) }));
    const needle = filter.toLocaleLowerCase();
    const shown = needle ? chats.filter(({ title }) => title.toLocaleLowerCase().includes(needle)) : chats;

    const start = (
        <Button variant="secondary" size="sm" icon={SquarePen} onClick={onNew}>
            {t`Почати новий чат`}
        </Button>
    );

    return (
        <aside className={styles.sidebar} aria-label={t`Чати`}>
            <div className={styles.sidebarHeader}>
                {open ? <h2 className={styles.sidebarTitle}>{t`Чати`}</h2> : <h1 className={styles.sidebarTitle}>{t`Чати`}</h1>}
                <Button variant="primary" size="sm" iconOnly icon={SquarePen} onClick={onNew}>
                    {t`Новий чат`}
                </Button>
            </div>
            <SearchInput compact value={filter} onSearch={setFilter} placeholder={t`Пошук чатів`} />

            {isPending ? (
                <SkeletonList rows={7} />
            ) : error ? null : shown.length === 0 ? (
                filter ? (
                    <div className={styles.nothing}>
                        <p className={styles.pickerHint}>{t`Нічого не знайдено.`}</p>
                        {start}
                    </div>
                ) : (
                    <EmptyState
                        icon={MessagesSquare}
                        title={t`Чатів ще немає`}
                        text={t`Почніть розмову з колегою або створіть груповий чат.`}
                    >
                        {start}
                    </EmptyState>
                )
            ) : (
                <nav aria-label={t`Список чатів`}>
                    <ul className={styles.chatList}>
                        {shown.map(({ chat, title }) => (
                            <li key={chat.id}>
                                {isElsewhere(chat.organizationCode, organization?.code) ? (
                                    <a className={styles.chatLink} href={`/o/${chat.organizationCode}/chats/${chat.id}`}>
                                        <ChatAvatar kind={chat.kind} others={chat.members} />
                                        <span className={styles.chatText}>
                                            <span className={styles.chatTop}>
                                                <span className={styles.chatName} title={title}>
                                                    {title}
                                                </span>
                                                <time className={styles.chatTime} dateTime={chat.lastActivityAt}>
                                                    {formatShortMoment(chat.lastActivityAt)}
                                                </time>
                                            </span>
                                            <span className={styles.chatBottom}>
                                                <Preview
                                                    text={`${nameOf(chat.organizationCode)} · ${previewText(chat.lastMessage, chat.kind, me)}`}
                                                />
                                                {chat.unreadCount > 0 && (
                                                    <span className={styles.unread} aria-label={t`Непрочитаних: ${chat.unreadCount}`}>
                                                        {chat.unreadCount > 99 ? "99+" : chat.unreadCount}
                                                    </span>
                                                )}
                                            </span>
                                        </span>
                                    </a>
                                ) : (
                                    <NavLink
                                        to={`/chats/${chat.id}`}
                                        className={({ isActive }) =>
                                            [styles.chatLink, isActive && styles.chatActive].filter(Boolean).join(" ")
                                        }
                                    >
                                        <ChatAvatar kind={chat.kind} others={chat.members} />
                                        <span className={styles.chatText}>
                                            <span className={styles.chatTop}>
                                                <span className={styles.chatName} title={title}>
                                                    {title}
                                                </span>
                                                <time className={styles.chatTime} dateTime={chat.lastActivityAt}>
                                                    {formatShortMoment(chat.lastActivityAt)}
                                                </time>
                                            </span>
                                            <span className={styles.chatBottom}>
                                                <Preview text={previewText(chat.lastMessage, chat.kind, me)} />
                                                {chat.unreadCount > 0 && (
                                                    <span className={styles.unread} aria-label={t`Непрочитаних: ${chat.unreadCount}`}>
                                                        {chat.unreadCount > 99 ? "99+" : chat.unreadCount}
                                                    </span>
                                                )}
                                            </span>
                                        </span>
                                    </NavLink>
                                )}
                            </li>
                        ))}
                    </ul>
                </nav>
            )}
        </aside>
    );
}

/** What a chat's last message is shown by. */
interface PreviewProps {
    /** The text, which the list cuts to one line. */
    text: string;
}

/**
 * The last message of a chat in one line. The line is cut where the list is narrow, so the whole text is its tooltip,
 * as the chat's name beside it has.
 */
function Preview({ text }: PreviewProps) {
    return (
        <span className={styles.chatPreview} title={text}>
            {text}
        </span>
    );
}
