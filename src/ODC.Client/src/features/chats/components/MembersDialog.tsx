import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { BriefcaseBusiness, Eraser, LogOut, Trash2, UserMinus, UserPlus } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { ChatDetailsDto, UserLookupItemDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { useReveal } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { confirm, confirmWithOption } from "@/shared/ui/ConfirmHost";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { chatApi, chatKeys, chatQuery, forgetHistory } from "@/features/chats/api/chatsApi";
import styles from "./chats.module.css";
import { NewChatDialog } from "./NewChatDialog";
import { PeoplePicker } from "./PeoplePicker";

/** How many people of the chat stand on one page of the list. */
const pageSize = 10;

/**
 * Props of {@link MembersDialog}.
 */
export interface MembersDialogProps {
    /** Whether the dialog is open. */
    readonly open: boolean;
    /** Closes the dialog. */
    readonly onClose: () => void;
    /** The chat. */
    readonly chat: ChatDetailsDto;
    /** The current user. */
    readonly me: string;
}

/**
 * The people of a chat, first the list (ten a page), then what changes it, at the end what ends the chat for the user. In
 * a group anyone renames the chat and adds people, the owner removes people, and everyone may leave; adding people to a
 * one-to-one chat starts a new group with the other person (the one-to-one chat stays).
 * Everyone may clear the history for themselves; a one-to-one chat is deleted for one person or both, a group chat for
 * everyone by its owner. The chat of a deal takes its name and people from the deal: here they are only shown.
 * @param props The props.
 * @returns The dialog.
 */
export function MembersDialog({ open, onClose, chat, me }: MembersDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const navigate = useNavigate();
    const [title, setTitle] = useState(chat.title ?? "");
    const [adding, setAdding] = useState<readonly UserLookupItemDto[]>([]);
    const [busy, setBusy] = useState(false);
    const [groupFromDirect, setGroupFromDirect] = useState(false);
    const [page, setPage] = useState(1);
    const [addedId, setAddedId] = useState<string | null>(null);
    const addedMember = useReveal<HTMLLIElement>(addedId);
    const members = pageOf(chat.members, page, pageSize);
    const isGroup = chat.kind === "Group";
    const ofDeal = chat.dealRoomId !== null;
    const owner = chat.myRole === "Owner" && !ofDeal;
    const peer = chat.members.find((m) => m.user.id !== me);

    /**
     * Runs a change and refreshes the chat (the other members get it live).
     * @param change The change.
     * @param fallback The message when it fails.
     */
    async function run(change: () => Promise<unknown>, fallback: string): Promise<void> {
        setBusy(true);
        try {
            await change();
            await queryClient.invalidateQueries({ queryKey: chatKeys.details(chat.id) });
            await queryClient.invalidateQueries({ queryKey: chatKeys.list });
        } catch (failure) {
            toast(describeError(failure, fallback), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    /**
     * Adds the chosen people and shows the first of them in the list, which stands above the form and is sorted by name:
     * they may be on another page.
     */
    async function addPeople(): Promise<void> {
        const added = new Set(adding.map((person) => person.id));
        await run(
            async () => {
                await chatApi.addMembers(chat.id, [...added]);
                setAdding([]);
            },
            t`Не вдалося додати людей. Спробуйте ще раз.`,
        );
        const current = queryClient.getQueryData(chatQuery(chat.id).queryKey)?.members ?? [];
        const first = current.findIndex((member) => added.has(member.user.id));
        const person = current[first];
        if (person) {
            setPage(Math.floor(first / pageSize) + 1);
            setAddedId(person.user.id);
        }
    }

    /**
     * Removes a person from the group after a confirmation (the owner).
     * @param person The person.
     */
    async function removeMember(person: ChatDetailsDto["members"][number]["user"]): Promise<void> {
        const confirmed = await confirm({
            title: t`Вилучити учасника з чату?`,
            text: t`${person.fullName} не матиме доступу до чату, доки хтось із учасників не додасть цю людину знову.`,
            confirmText: t`Вилучити`,
            danger: true,
        });
        if (confirmed) {
            await run(() => chatApi.removeMember(chat.id, person.id), t`Не вдалося вилучити людину з чату. Спробуйте ще раз.`);
        }
    }

    /**
     * Leaves the chat after a confirmation.
     */
    async function leave(): Promise<void> {
        const confirmed = await confirm({
            title: t`Вийти з чату?`,
            text: t`Чат зникне з Вашого списку. Повернутися можна, лише якщо хтось із учасників додасть Вас знову.`,
            confirmText: t`Вийти з чату`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        try {
            await chatApi.removeMember(chat.id, me);
            queryClient.removeQueries({ queryKey: chatKeys.thread(chat.id) });
            await queryClient.invalidateQueries({ queryKey: chatKeys.list });
            onClose();
            void navigate("/chats", { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося вийти з чату. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Leaves the page of a chat that is gone for the user.
     */
    async function closeChat(): Promise<void> {
        onClose();
        await navigate("/chats", { replace: true });
        queryClient.removeQueries({ queryKey: chatKeys.thread(chat.id) });
        queryClient.removeQueries({ queryKey: chatKeys.details(chat.id) });
        await queryClient.invalidateQueries({ queryKey: chatKeys.list });
    }

    /**
     * Deletes a one-to-one chat for the user, or for both people when the check box is ticked.
     */
    async function deleteDirect(): Promise<void> {
        const forBoth = await confirmWithOption({
            title: t`Видалити чат?`,
            text: t`Історія зникне лише у Вас. Чат повернеться до списку, щойно надійде нове повідомлення.`,
            confirmText: t`Видалити`,
            danger: true,
            option: {
                label: t`Видалити також у співрозмовника: ${peer?.user.fullName ?? ""}`,
                hint: t`Чат з усіма повідомленнями й файлами буде видалено в обох співрозмовників. Цю дію не можна скасувати.`,
            },
        });
        if (forBoth === null) {
            return;
        }

        try {
            await (forBoth ? chatApi.deleteChat(chat.id) : chatApi.clearHistory(chat.id));
            await closeChat();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити чат. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Clears the history of a group chat for the user after a confirmation.
     */
    async function clearHistory(): Promise<void> {
        const confirmed = await confirm({
            title: t`Очистити історію?`,
            text: t`Повідомлення зникнуть лише у Вас, інші учасники чату й надалі їх бачитимуть.`,
            confirmText: t`Очистити`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        try {
            await chatApi.clearHistory(chat.id);
            await forgetHistory(queryClient, chat.id);
            await queryClient.invalidateQueries({ queryKey: chatKeys.list });
            onClose();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося очистити історію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes a group chat for everyone after a confirmation (the owner).
     */
    async function deleteGroup(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити чат для всіх?`,
            text: t`Чат з усіма повідомленнями й файлами буде видалено для всіх учасників. Цю дію не можна скасувати.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        try {
            await chatApi.deleteChat(chat.id);
            await closeChat();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити чат. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    if (groupFromDirect && peer) {
        return (
            <NewChatDialog
                open
                initial={[
                    { id: peer.user.id, fullName: peer.user.fullName, email: "", position: peer.position, photoId: peer.user.photoId },
                ]}
                onClose={() => {
                    setGroupFromDirect(false);
                    onClose();
                }}
            />
        );
    }

    return (
        <Dialog open={open} onClose={onClose} title={isGroup ? t`Учасники чату` : t`Про чат`}>
            <div className={styles.dialogBody}>
                <ul className={styles.memberList}>
                    {members.items.map((member) => (
                        <li key={member.user.id} ref={member.user.id === addedId ? addedMember : undefined} className={styles.member}>
                            <PersonName
                                name={member.user.fullName}
                                photoId={member.user.photoId}
                                meta={member.isActive ? member.position : t`Обліковий запис заблоковано`}
                            />
                            {member.role === "Owner" && isGroup && !ofDeal && <Badge tone="outline">{t`Власник`}</Badge>}
                            {member.user.id === me && <Badge>{t`Ви`}</Badge>}
                            {isGroup && owner && member.user.id !== me && (
                                <Button
                                    variant="ghost"
                                    iconOnly
                                    icon={UserMinus}
                                    disabled={busy}
                                    onClick={() => void removeMember(member.user)}
                                >
                                    {t`Вилучити з чату: ${member.user.fullName}`}
                                </Button>
                            )}
                        </li>
                    ))}
                </ul>
                <Pager page={members.page} pageSize={pageSize} totalCount={members.totalCount} onPage={setPage} />

                {ofDeal ? (
                    <div className={layout.stackSm}>
                        <p className={[layout.textSm, layout.muted].join(" ")}>
                            {t`Це чат угоди: його назву й учасників змінюють на сторінці угоди.`}
                        </p>
                        <div className={styles.dialogActions}>
                            <ButtonLink to={`/deals/${chat.dealRoomId}`} variant="secondary" icon={BriefcaseBusiness}>
                                {t`До угоди`}
                            </ButtonLink>
                        </div>
                    </div>
                ) : isGroup ? (
                    <section className={styles.addPeople} aria-label={t`Додати людей`}>
                        <h3 className={styles.sectionTitle}>{t`Додати людей`}</h3>
                        <PeoplePicker selected={adding} onChange={setAdding} exclude={chat.members.map((m) => m.user.id)} />
                        {adding.length > 0 && (
                            <p className={[layout.textSm, layout.muted].join(" ")}>
                                {t`Нові учасники побачать усі попередні повідомлення та файли цього чату.`}
                            </p>
                        )}
                        <div className={styles.dialogActions}>
                            <Button icon={UserPlus} disabled={adding.length === 0} busy={busy} onClick={() => void addPeople()}>
                                {t`Додати`}
                            </Button>
                        </div>
                    </section>
                ) : (
                    <div className={styles.dialogActions}>
                        <Button variant="secondary" icon={UserPlus} onClick={() => setGroupFromDirect(true)}>
                            {t`Створити груповий чат`}
                        </Button>
                        <Button variant="dangerQuiet" icon={Trash2} onClick={() => void deleteDirect()}>
                            {t`Видалити чат`}
                        </Button>
                    </div>
                )}

                {isGroup && !ofDeal && (
                    <form
                        className={styles.renameRow}
                        onSubmit={(event) => {
                            event.preventDefault();
                            void run(() => chatApi.rename(chat.id, title), t`Не вдалося змінити назву. Спробуйте ще раз.`);
                        }}
                    >
                        <Field label={t`Назва чату`} className={styles.grow}>
                            {(control) => (
                                <TextInput {...control} value={title} maxLength={120} onChange={(event) => setTitle(event.target.value)} />
                            )}
                        </Field>
                        <Button type="submit" variant="secondary" disabled={busy || title.trim() === (chat.title ?? "")}>
                            {t`Зберегти`}
                        </Button>
                    </form>
                )}

                {isGroup && (
                    <div className={styles.chatActions}>
                        {!ofDeal && (
                            <Button variant="secondary" icon={LogOut} onClick={() => void leave()}>
                                {t`Вийти з чату`}
                            </Button>
                        )}
                        <Button variant="secondary" icon={Eraser} onClick={() => void clearHistory()}>
                            {t`Очистити історію`}
                        </Button>
                        {owner && (
                            <Button variant="dangerQuiet" icon={Trash2} onClick={() => void deleteGroup()}>
                                {t`Видалити чат для всіх`}
                            </Button>
                        )}
                    </div>
                )}
            </div>
        </Dialog>
    );
}
