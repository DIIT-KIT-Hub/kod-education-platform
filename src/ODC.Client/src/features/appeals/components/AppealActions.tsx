import { useLingui } from "@lingui/react/macro";
import { CalendarClock, CircleCheck, Eraser, Forward, RotateCcw, UserCheck } from "lucide-react";
import { useState } from "react";
import type { AppealDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";

/** The actions that open a dialog. */
export type AppealDialog = "assign" | "extend" | "redirect" | "close" | "reopen" | "answer" | "file";

/**
 * Props of {@link AppealActions}.
 */
export interface AppealActionsProps {
    /** The appeal. */
    readonly appeal: AppealDto;
    /** Opens the dialog of an action. */
    readonly onOpen: (dialog: AppealDialog) => void;
}

/**
 * What the reader may do with an appeal now. The next step stands out: whom to give it to, then how to close it.
 * @param props The props.
 * @returns The card, or nothing for whoever only reads.
 */
export function AppealActions({ appeal, onOpen }: AppealActionsProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const [erasing, setErasing] = useState(false);
    const { canAssign, extendUntil, redirectBy, canClose, canReopen, canErase } = appeal.rights;
    const mayExtend = extendUntil !== null;
    const mayRedirect = redirectBy !== null && redirectBy >= appeal.receivedOn;
    if (!canAssign && !mayExtend && !mayRedirect && !canClose && !canReopen && !canErase) {
        return null;
    }

    const isNextAssign = canAssign && appeal.executor === null;

    /**
     * Erases the applicant's data after a question; the server asks for the second factor again.
     */
    async function erase(): Promise<void> {
        const agreed = await confirm({
            title: t`Видалити персональні дані?`,
            text: t`Ім'я, контакти, зміст звернення та примітки буде видалено назавжди. Короткий зміст, строки й підсумок залишаться для звітів. Документи звернення не зміняться.`,
            confirmText: t`Видалити персональні дані`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setErasing(true);
        await run(() => appealsApi.erase(appeal.id, appeal.revision), t`Персональні дані видалено`);
        setErasing(false);
    }

    return (
        <Card title={t`Дії`}>
            <div className={layout.stackSm}>
                {canAssign && (
                    <Button block variant={isNextAssign ? "primary" : "secondary"} icon={UserCheck} onClick={() => onOpen("assign")}>
                        {isNextAssign ? t`Призначити виконавця` : t`Змінити призначення`}
                    </Button>
                )}
                {canClose && (
                    <Button block variant={isNextAssign ? "secondary" : "primary"} icon={CircleCheck} onClick={() => onOpen("close")}>
                        {t({ message: "Закрити звернення", context: "appeal" })}
                    </Button>
                )}
                {mayExtend && (
                    <Button block variant="secondary" icon={CalendarClock} onClick={() => onOpen("extend")}>
                        {t`Продовжити строк`}
                    </Button>
                )}
                {mayRedirect && (
                    <Button block variant="secondary" icon={Forward} onClick={() => onOpen("redirect")}>
                        {t`Переслати за належністю`}
                    </Button>
                )}
                {canReopen && (
                    <Button block variant="secondary" icon={RotateCcw} onClick={() => onOpen("reopen")}>
                        {t`Повернути до роботи`}
                    </Button>
                )}
                {canErase && (
                    <Button block variant="dangerQuiet" icon={Eraser} busy={erasing} onClick={() => void erase()}>
                        {t`Видалити персональні дані`}
                    </Button>
                )}
            </div>
        </Card>
    );
}
