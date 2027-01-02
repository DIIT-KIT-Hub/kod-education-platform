import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, BriefcaseBusiness, MessageSquareOff, Users } from "lucide-react";
import { useRef, useState } from "react";
import { isRefusal } from "@/shared/api/loadErrors";
import { useCurrentUser } from "@/shared/session/session";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Skeleton, SkeletonMessages } from "@/shared/ui/Skeleton";
import { applyRead, chatApi, chatQuery, threadQuery } from "@/features/chats/api/chatsApi";
import { chatTitle, shortName } from "@/features/chats/lib/display";
import { useTyping } from "@/features/chats/lib/typing";
import { ChatAvatar } from "./ChatAvatar";
import styles from "./chats.module.css";
import { Composer } from "./Composer";
import { MembersDialog } from "./MembersDialog";
import { MessageList } from "./MessageList";

/**
 * Props of {@link Conversation}.
 */
export interface ConversationProps {
    /** The chat. */
    readonly chatId: string;
    /** Whether it stands inside another page (a deal), which has the name, the people and the title of its own. */
    readonly embedded?: boolean;
}

/**
 * An open chat: the header with the people, the messages, who is typing and the editor. Reading the end of the
 * conversation marks it as read (the other pages of the user and the other person's "seen" follow live).
 * @param props The props.
 * @returns The conversation.
 */
export function Conversation({ chatId, embedded = false }: ConversationProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const me = useCurrentUser().id;
    // A chat the user left or that was deleted is the page's own state; other failures are a toast.
    const details = useQuery({ ...chatQuery(chatId), meta: { loadErrors: "refusal-is-content" } });
    const thread = useQuery({ ...threadQuery(chatId), meta: { loadErrors: "refusal-is-content" } });
    const [membersOpen, setMembersOpen] = useState(false);
    const reported = useRef(0);

    if (isRefusal(details.error)) {
        return (
            <EmptyState icon={MessageSquareOff} title={t`Чат не знайдено`} text={t`Можливо, Вас вилучили з чату або його видалено.`}>
                {!embedded && (
                    <ButtonLink to="/chats" variant="secondary">
                        {t`До чатів`}
                    </ButtonLink>
                )}
            </EmptyState>
        );
    }

    if (!details.data || !thread.data) {
        return (
            <div className={styles.conversation}>
                {!embedded && (
                    <header className={styles.conversationHeader} aria-hidden="true">
                        <Skeleton shape="circle" height="2.5rem" />
                        <div className={styles.conversationTitle}>
                            <Skeleton width="12rem" height="1rem" />
                            <Skeleton width="8rem" height="0.75rem" />
                        </div>
                    </header>
                )}
                <SkeletonMessages count={8} />
            </div>
        );
    }

    const chat = details.data;
    const others = chat.members.filter((m) => m.user.id !== me);
    const title = chatTitle({ ...chat, members: chat.members.map((m) => m.user), memberCount: chat.members.length }, me);
    // A one-to-one chat with a person who left the organization stays as history: nothing more can be sent.
    const peerLeft = chat.kind === "Direct" && others[0]?.hasLeft === true;
    const subtitle = peerLeft
        ? t`Більше не працює в цій організації`
        : chat.kind === "Direct"
          ? (others[0]?.position ?? "")
          : t`Учасників: ${chat.members.length}`;
    const aboutLabel = chat.kind === "Group" ? t`Учасники` : t`Про чат`;
    const myRead = chat.members.find((m) => m.user.id === me)?.lastReadSequence ?? 0;
    const peerRead = chat.kind === "Direct" ? (others[0]?.lastReadSequence ?? 0) : 0;

    /**
     * Marks the conversation as read up to the newest message the user saw.
     * @param sequence The number of the message.
     */
    function seen(sequence: number): void {
        if (sequence <= Math.max(myRead, reported.current)) {
            return;
        }

        reported.current = sequence;
        applyRead(queryClient, chatId, me, sequence, me);
        void chatApi.markRead(chatId, sequence).catch(() => {
            reported.current = 0;
        });
    }

    return (
        <div className={styles.conversation}>
            {!embedded && (
                <>
                    <DocumentTitle>{title}</DocumentTitle>
                    <header className={styles.conversationHeader}>
                        <ButtonLink to="/chats" variant="ghost" iconOnly icon={ArrowLeft} className={styles.back}>
                            {t`До чатів`}
                        </ButtonLink>
                        <ChatAvatar kind={chat.kind} others={others.map((m) => m.user)} />
                        <div className={styles.conversationTitle}>
                            <h1 title={title}>{title}</h1>
                            {subtitle && <p>{subtitle}</p>}
                        </div>
                        {chat.dealRoomId && (
                            <ButtonLink
                                to={`/deals/${chat.dealRoomId}`}
                                variant="ghost"
                                icon={BriefcaseBusiness}

                                className={styles.about}
                            >
                                <span className={styles.aboutLabel}>{t`До угоди`}</span>
                            </ButtonLink>
                        )}
                        {/* Phones show only the icon: the width belongs to the name of the chat. */}
                        <Button
                            variant="ghost"
                            icon={Users}
                            title={aboutLabel}
                            className={styles.about}
                            onClick={() => setMembersOpen(true)}
                        >
                            <span className={styles.aboutLabel}>{aboutLabel}</span>
                        </Button>
                    </header>
                </>
            )}

            <MessageList
                chatId={chatId}
                kind={chat.kind}
                thread={thread.data}
                me={me}
                peerRead={peerRead}
                onSeen={seen}
                peerName={others[0]?.user.fullName}
            />

            <TypingLine chatId={chatId} me={me} />
            {peerLeft || chat.isClosed ? (
                <p className={styles.closed}>
                    {peerLeft
                        ? t`Співрозмовник більше не працює в цій організації. Написати сюди вже не можна, але листування збережено.`
                        : t`Угоду закрито. Написати сюди вже не можна, але листування збережено.`}
                </p>
            ) : (
                <Composer chatId={chatId} />
            )}

            {membersOpen && <MembersDialog open onClose={() => setMembersOpen(false)} chat={chat} me={me} />}
        </div>
    );
}

/**
 * Who is typing in the chat now, apart from the user. A component of its own, so a signal renders this line and not the
 * whole conversation.
 * @param props The props.
 * @param props.chatId The chat.
 * @param props.me The current user.
 * @returns The line (empty while nobody types).
 */
function TypingLine({ chatId, me }: { readonly chatId: string; readonly me: string }) {
    const { t } = useLingui();
    const typing = useTyping(chatId).filter((user) => user.id !== me);
    const first = typing[0];
    const typingText = !first
        ? ""
        : typing.length === 1
          ? t`${shortName(first.fullName)} пише…`
          : t`${typing.map((user) => shortName(user.fullName).split(" ")[1] ?? user.fullName).join(", ")} пишуть…`;

    return (
        <p className={styles.typing} aria-live="polite">
            {typingText}
        </p>
    );
}
