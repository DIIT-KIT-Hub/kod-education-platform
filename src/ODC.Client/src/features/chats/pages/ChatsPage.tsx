import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { MessageCircle, MessagesSquare, SquarePen } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { useLocation, useNavigate, useParams } from "react-router";
import { isElsewhere } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import type { ChatSummaryDto } from "@/shared/api/schema";
import { asksToStartChat } from "@/shared/lib/startChat";
import { useViewParams } from "@/shared/lib/viewParams";
import { useOrganization } from "@/shared/session/session";
import { Button } from "@/shared/ui/Button";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SkeletonMessages } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { chatApi, chatKeys, chatsQuery } from "@/features/chats/api/chatsApi";
import { ChatList } from "@/features/chats/components/ChatList";
import styles from "@/features/chats/components/chats.module.css";
import { Conversation } from "@/features/chats/components/Conversation";
import { NewChatDialog } from "@/features/chats/components/NewChatDialog";

/**
 * Finds the one-to-one chat the user already has with a person in the organization of the page.
 * @param chats The chats of the user, when they are loaded.
 * @param userId The person.
 * @param organization The code of the page's organization.
 * @returns The chat's identifier, if there is one in the list.
 */
function directChatWith(
    chats: readonly ChatSummaryDto[] | undefined,
    userId: string,
    organization: string | undefined,
): string | undefined {
    return chats?.find(
        (chat) =>
            chat.kind === "Direct" &&
            !isElsewhere(chat.organizationCode, organization) &&
            chat.members.some((member) => member.id === userId),
    )?.id;
}

/**
 * The chats: the list on the left and the open conversation on the right, like in Teams. Phones show one of them:
 * the list, or the conversation with a way back. A link of another page to `/chats?with={userId}` (a person's row in the
 * structure) opens the one-to-one chat with that person. A new chat begins by itself only when the person pressed such a
 * link of the cabinet (the history state says so: `startsChat`); the address alone — a link in an e-mail or on another
 * site — opens a chat that exists and otherwise asks, since a new chat lets the other person write here.
 * @returns The page.
 */
export function ChatsPage() {
    const { t } = useLingui();
    const { chatId } = useParams();
    const navigate = useNavigate();
    const location = useLocation();
    const queryClient = useQueryClient();
    const organization = useOrganization();
    const [params] = useViewParams();
    const [creating, setCreating] = useState(false);
    const [starting, setStarting] = useState<string | null>(null);
    const person = params.get("with");
    const pressed = asksToStartChat(location.state);
    const chats = useQuery(chatsQuery);
    const existing = person ? directChatWith(chats.data, person, organization?.code) : undefined;
    const asked = useRef<string | null>(null);
    const mounted = useRef(false);

    /**
     * Opens the one-to-one chat with a person in place of the address that asked for it, so Back leads to where the link
     * was. A person who went elsewhere before the answer stays there.
     * @param userId The person.
     */
    async function openChatWith(userId: string): Promise<void> {
        const stillWanted = () => mounted.current && asked.current === userId;
        try {
            const { id } = await chatApi.openDirect(userId);
            void queryClient.invalidateQueries({ queryKey: chatKeys.list });
            if (stillWanted()) {
                await navigate(`/chats/${id}`, { replace: true });
            }
        } catch (failure) {
            if (stillWanted()) {
                toast(describeError(failure, t`Не вдалося почати чат. Спробуйте ще раз.`), { tone: "error" });
                await navigate("/chats", { replace: true });
            }
        }
    }

    /**
     * Begins the chat a pressed link of the cabinet asked for.
     * @param userId The person.
     */
    const openPressed = useEffectEvent((userId: string): void => {
        void openChatWith(userId);
    });

    /**
     * Opens the chat the user already has with the person in place of the address that asked for it.
     * @param id The chat.
     */
    const openExisting = useEffectEvent((id: string): void => {
        void navigate(`/chats/${id}`, { replace: true });
    });

    useEffect(() => {
        mounted.current = true;
        return () => {
            mounted.current = false;
        };
    }, []);

    // Asked once per link: the address moving into the history state renders the page again with the same person. Without
    // the press of a link of the cabinet nothing is created: a chat that exists opens, a new one waits for the button.
    useEffect(() => {
        if (!person) {
            asked.current = null;
        } else if (asked.current !== person) {
            if (pressed) {
                asked.current = person;
                openPressed(person);
            } else if (existing) {
                asked.current = person;
                openExisting(existing);
            }
        }
    }, [person, pressed, existing]);

    /**
     * Begins the chat with the person of the address: the press the address alone could not give.
     */
    function startChat(): void {
        if (person && asked.current !== person) {
            asked.current = person;
            setStarting(person);
            void openChatWith(person);
        }
    }

    // What the address alone leads to: the chat that exists (being opened), or the question whether to begin one.
    const offered = person !== null && !pressed && !existing && !chats.isPending;

    return (
        <div className={styles.page} data-fill="" data-open={chatId || person ? "" : undefined}>
            <ChatList open={chatId !== undefined} onNew={() => setCreating(true)} />
            <section className={styles.pane}>
                {chatId ? (
                    <Conversation key={chatId} chatId={chatId} />
                ) : offered ? (
                    <>
                        <DocumentTitle>{t`Чати`}</DocumentTitle>
                        <EmptyState
                            icon={MessageCircle}
                            title={t`Почати новий чат?`}
                            text={t`За цим посиланням починається чат із людиною, з якою Ви ще не листувалися.`}
                        >
                            <Button icon={MessageCircle} busy={starting === person} onClick={startChat}>
                                {t`Почати чат`}
                            </Button>
                        </EmptyState>
                    </>
                ) : person ? (
                    <div className={styles.conversation}>
                        <DocumentTitle>{t`Чати`}</DocumentTitle>
                        <SkeletonMessages count={8} />
                    </div>
                ) : (
                    <>
                        <DocumentTitle>{t`Чати`}</DocumentTitle>
                        <EmptyState icon={MessagesSquare} title={t`Оберіть чат`} text={t`Або почніть нову розмову з колегою чи групою.`}>
                            <Button icon={SquarePen} onClick={() => setCreating(true)}>
                                {t`Новий чат`}
                            </Button>
                        </EmptyState>
                    </>
                )}
            </section>
            {creating && <NewChatDialog open onClose={() => setCreating(false)} />}
        </div>
    );
}
