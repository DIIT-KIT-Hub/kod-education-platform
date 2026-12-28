import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router";
import { isElsewhere } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import { pageOf } from "@/shared/lib/pagedList";
import { useCurrentUser, useOrganization } from "@/shared/session/session";
import { Avatar } from "@/shared/ui/Avatar";
import { Dialog } from "@/shared/ui/Dialog";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { chatApi, chatKeys, chatsQuery, peopleQuery } from "@/features/chats/api/chatsApi";
import { chatTitle } from "@/features/chats/lib/display";
import { ChatAvatar } from "./ChatAvatar";
import styles from "./chats.module.css";

/** How many chats and people stand on one page of the list. */
const pageSize = 10;

/**
 * Props of {@link ForwardDialog}.
 */
export interface ForwardDialogProps {
    /** Whether the dialog is open. */
    readonly open: boolean;
    /** Closes the dialog. */
    readonly onClose: () => void;
    /** The chat of the messages. */
    readonly chatId: string;
    /** The messages to forward. */
    readonly messageIds: readonly string[];
}

/**
 * Chooses where to forward messages: one of the user's chats (the search filters them by name) or, for a search of two
 * characters or more, a colleague without a one-to-one chat yet (the chat is opened). The forwarded messages appear in
 * that chat with the names of their original authors, and the user goes there. The chats come before the people, ten a page.
 * @param props The props.
 * @returns The dialog.
 */
export function ForwardDialog({ open, onClose, chatId, messageIds }: ForwardDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const navigate = useNavigate();
    const me = useCurrentUser().id;
    const workplace = useOrganization();
    const organization = workplace?.code;
    const isGuest = workplace?.access === "Guest";
    const [filter, setFilter] = useState("");
    const [page, setPage] = useState(1);
    const [busy, setBusy] = useState(false);
    const chats = useQuery(chatsQuery);
    const people = useQuery(peopleQuery(filter));

    const needle = filter.trim().toLocaleLowerCase();
    // The list gathers the chats of all organizations, but a message is forwarded only within its own.
    const listed = (chats.data ?? [])
        .filter((chat) => !isElsewhere(chat.organizationCode, organization))
        .map((chat) => ({ chat, title: chatTitle(chat, me) }));
    const shownChats = needle ? listed.filter(({ title }) => title.toLocaleLowerCase().includes(needle)) : listed;

    // People already in a one-to-one chat are found among the chats.
    const direct = new Set(listed.filter(({ chat }) => chat.kind === "Direct").flatMap(({ chat }) => chat.members.map((m) => m.id)));
    const shownPeople = needle.length >= 2 ? (people.data ?? []).filter((person) => !direct.has(person.id)) : [];
    const shown = pageOf(
        [
            ...shownChats.map(({ chat, title }) => ({ kind: "chat" as const, chat, title })),
            ...shownPeople.map((person) => ({ kind: "person" as const, person })),
        ],
        page,
        pageSize,
    );

    /**
     * Searches the chats and the people, from the first page.
     * @param value The search text.
     */
    function searchFor(value: string): void {
        setFilter(value);
        setPage(1);
    }

    /**
     * Forwards the messages to a chat and opens it.
     * @param target The chat, or a person whose one-to-one chat is opened first.
     */
    async function forward(target: { readonly chatId: string } | { readonly userId: string; readonly email: string }): Promise<void> {
        setBusy(true);
        try {
            const to =
                "chatId" in target ? target.chatId : (await chatApi.openDirect(target.userId, isGuest ? target.email : undefined)).id;
            await chatApi.forward(to, chatId, messageIds);
            await queryClient.invalidateQueries({ queryKey: chatKeys.list });
            onClose();
            toast(messageIds.length === 1 ? t`Повідомлення переслано` : t`Повідомлення переслано (${messageIds.length})`);
            if (to !== chatId) {
                void navigate(`/chats/${to}`);
            }
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося переслати повідомлення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Dialog open={open} onClose={onClose} title={t`Переслати в чат`}>
            <div className={styles.dialogBody}>
                <SearchInput value={filter} onSearch={searchFor} placeholder={t`Чат або людина`} autoFocus />

                {chats.isPending ? (
                    <SkeletonList rows={5} />
                ) : (
                    <ul key={shown.page} className={styles.people} aria-label={t`Куди переслати`} aria-busy={busy}>
                        {shown.items.map((target) =>
                            target.kind === "chat" ? (
                                <li key={target.chat.id}>
                                    <button
                                        type="button"
                                        className={styles.person}
                                        disabled={busy}
                                        onClick={() => void forward({ chatId: target.chat.id })}
                                    >
                                        <ChatAvatar kind={target.chat.kind} others={target.chat.members} />
                                        <span className={styles.personText}>
                                            <span className={styles.personName}>{target.title}</span>
                                            <span className={styles.personMeta}>
                                                {target.chat.kind === "Group" ? t`Учасників: ${target.chat.memberCount}` : t`Особистий чат`}
                                            </span>
                                        </span>
                                    </button>
                                </li>
                            ) : (
                                <li key={target.person.id}>
                                    <button
                                        type="button"
                                        className={styles.person}
                                        disabled={busy}
                                        onClick={() => void forward({ userId: target.person.id, email: target.person.email })}
                                    >
                                        <Avatar name={target.person.fullName} photoId={target.person.photoId} size="sm" decorative />
                                        <span className={styles.personText}>
                                            <span className={styles.personName}>{target.person.fullName}</span>
                                            <span className={styles.personMeta}>{target.person.position ?? target.person.email}</span>
                                        </span>
                                    </button>
                                </li>
                            ),
                        )}
                    </ul>
                )}
                {!chats.isPending && <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />}

                {!chats.isPending && shownChats.length === 0 && shownPeople.length === 0 && (
                    <p className={styles.pickerHint}>{needle.length >= 2 && people.isFetching ? t`Шукаємо…` : t`Нічого не знайдено.`}</p>
                )}
            </div>
        </Dialog>
    );
}
