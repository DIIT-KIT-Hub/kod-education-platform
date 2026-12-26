import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { MessagesSquare, SquarePen } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router";
import { describeError } from "@/shared/api/problem";
import { useViewParams } from "@/shared/lib/viewParams";
import { Button } from "@/shared/ui/Button";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SkeletonMessages } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { chatApi, chatKeys } from "@/features/chats/api/chatsApi";
import { ChatList } from "@/features/chats/components/ChatList";
import styles from "@/features/chats/components/chats.module.css";
import { Conversation } from "@/features/chats/components/Conversation";
import { NewChatDialog } from "@/features/chats/components/NewChatDialog";

/**
 * The chats: the list on the left and the open conversation on the right, like in Teams. Phones show one of them:
 * the list, or the conversation with a way back. A link of another page to `/chats?with={userId}` (a person's row in the
 * structure) opens the one-to-one chat with that person, a new one when there is none yet.
 * @returns The page.
 */
export function ChatsPage() {
    const { t } = useLingui();
    const { chatId } = useParams();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params] = useViewParams();
    const [creating, setCreating] = useState(false);
    const person = params.get("with");
    const asked = useRef<string | null>(null);
    const mounted = useRef(false);

    /**
     * Opens the one-to-one chat with a person in place of the address that asked for it, so Back leads to where the link
     * was. A person who went elsewhere before the answer stays there.
     * @param userId The person.
     */
    const openChatWith = useEffectEvent(async (userId: string): Promise<void> => {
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
    });

    useEffect(() => {
        mounted.current = true;
        return () => {
            mounted.current = false;
        };
    }, []);

    // Asked once per link: the address moving into the history state renders the page again with the same person.
    useEffect(() => {
        if (asked.current !== person) {
            asked.current = person;
            if (person) {
                void openChatWith(person);
            }
        }
    }, [person]);

    return (
        <div className={styles.page} data-fill="" data-open={chatId || person ? "" : undefined}>
            <ChatList open={chatId !== undefined} onNew={() => setCreating(true)} />
            <section className={styles.pane}>
                {chatId ? (
                    <Conversation key={chatId} chatId={chatId} />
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
