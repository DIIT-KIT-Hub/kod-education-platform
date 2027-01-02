import { useLingui } from "@lingui/react/macro";
import { Archive, Lock, LockOpen, Pencil } from "lucide-react";
import { useState } from "react";
import type { DealRoomDto, DealRoomState } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { DealDialog } from "./DealDialog";

/**
 * What whoever leads a deal does with the whole of it: changes, closes, reopens it and moves it to the archive.
 * @param props The deal.
 * @returns The buttons; nothing for the others.
 */
export function DealActions({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const run = useDealChange();
    const [editing, setEditing] = useState(false);
    const [busy, setBusy] = useState<DealRoomState | null>(null);

    if (!deal.canLead) {
        return null;
    }

    /** What is asked before each change and said after it. */
    const words: Record<DealRoomState, { title: string; text: string; confirmText: string; done: string }> = {
        Open: {
            title: t`Відкрити угоду знову?`,
            text: t`Учасники знову зможуть писати в чаті, пропонувати файли й отримувати нові документи. Гості повернуться, якщо угода була в архіві.`,
            confirmText: t`Відкрити знову`,
            done: t`Угоду відкрито знову`,
        },
        Closed: {
            title: t`Закрити угоду?`,
            text: t`Склад документів і чат більше не змінюватимуться, але всі учасники й далі зможуть їх читати. Угоду можна відкрити знову.`,
            confirmText: t`Закрити угоду`,
            done: t`Угоду закрито`,
        },
        Archived: {
            title: t`Перенести угоду до архіву?`,
            text: t`Учасники з інших організацій втратять доступ до угоди, її чату й документів, доступних лише завдяки їй. Працівники й далі зможуть її читати.`,
            confirmText: t`Перенести до архіву`,
            done: t`Угоду перенесено до архіву`,
        },
    };

    /**
     * Changes the state of the deal after a confirmation.
     * @param state The new state.
     */
    async function change(state: DealRoomState): Promise<void> {
        const { done, ...question } = words[state];
        if (!(await confirm(question))) {
            return;
        }

        setBusy(state);
        await run(() => dealsApi.setState(deal.id, state, deal.revision), done);
        setBusy(null);
    }

    return (
        <>
            {deal.state === "Open" ? (
                <>
                    <Button
                        variant="secondary"
                        icon={Lock}
                        busy={busy === "Closed"}
                        disabled={busy !== null && busy !== "Closed"}
                        onClick={() => void change("Closed")}
                    >
                        {t`Закрити угоду`}
                    </Button>
                    <Button variant="secondary" icon={Pencil} disabled={busy !== null} onClick={() => setEditing(true)}>
                        {t`Змінити`}
                    </Button>
                </>
            ) : (
                <>
                    {deal.state === "Closed" && (
                        <Button
                            variant="secondary"
                            icon={Archive}
                            busy={busy === "Archived"}
                            disabled={busy !== null && busy !== "Archived"}
                            onClick={() => void change("Archived")}
                        >
                            {t`Перенести до архіву`}
                        </Button>
                    )}
                    <Button
                        variant="secondary"
                        icon={LockOpen}
                        busy={busy === "Open"}
                        disabled={busy !== null && busy !== "Open"}
                        onClick={() => void change("Open")}
                    >
                        {t`Відкрити знову`}
                    </Button>
                </>
            )}
            {editing && <DealDialog deal={deal} onClose={() => setEditing(false)} />}
        </>
    );
}
