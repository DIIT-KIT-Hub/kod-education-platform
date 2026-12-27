import { useLingui } from "@lingui/react/macro";
import {
    CalendarClock,
    CalendarMinus2,
    CircleCheck,
    CircleSlash,
    Eraser,
    Flag,
    FlagOff,
    Forward,
    RotateCcw,
    Undo2,
    UserCheck,
} from "lucide-react";
import { useState } from "react";
import type { AppealDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { offeredActions, type AppealDialog } from "@/features/appeals/lib/appeals";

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
    const [unplanning, setUnplanning] = useState(false);
    const { canErase } = appeal.rights;
    const offered = offeredActions(appeal);
    if (offered.length === 0 && !canErase) {
        return null;
    }

    const isNextAssign = offered.includes("assign") && appeal.executor === null;
    // The mark is taken off without a dialog: there is nothing to fill in.
    const mayUnplan = offered.includes("return") && appeal.return !== null;

    /**
     * Takes the mark of a return off.
     */
    async function unplanReturn(): Promise<void> {
        setUnplanning(true);
        await run(() => appealsApi.planReturn(appeal.id, { reason: null, revision: appeal.revision }), t`Позначку знято`);
        setUnplanning(false);
    }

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
                {offered.includes("assign") && (
                    <Button block variant={isNextAssign ? "primary" : "secondary"} icon={UserCheck} onClick={() => onOpen("assign")}>
                        {isNextAssign ? t`Призначити виконавця` : t`Змінити призначення`}
                    </Button>
                )}
                {offered.includes("close") && (
                    <Button block variant={isNextAssign ? "secondary" : "primary"} icon={CircleCheck} onClick={() => onOpen("close")}>
                        {t({ message: "Закрити звернення", context: "appeal" })}
                    </Button>
                )}
                {offered.includes("extend") && (
                    <Button block variant="secondary" icon={CalendarClock} onClick={() => onOpen("extend")}>
                        {t`Продовжити строк`}
                    </Button>
                )}
                {offered.includes("shorten") && (
                    <Button block variant="secondary" icon={CalendarMinus2} onClick={() => onOpen("shorten")}>
                        {t`Скоротити строк`}
                    </Button>
                )}
                {offered.includes("redirect") && (
                    <Button block variant="secondary" icon={Forward} onClick={() => onOpen("redirect")}>
                        {t`Переслати за належністю`}
                    </Button>
                )}
                {offered.includes("planReturn") && (
                    <Button block variant="secondary" icon={Flag} onClick={() => onOpen("planReturn")}>
                        {t`Позначити для повернення`}
                    </Button>
                )}
                {offered.includes("return") && (
                    <Button block variant="secondary" icon={Undo2} onClick={() => onOpen("return")}>
                        {t`Повернути заявнику`}
                    </Button>
                )}
                {mayUnplan && (
                    <Button block variant="secondary" icon={FlagOff} busy={unplanning} onClick={() => void unplanReturn()}>
                        {t`Зняти позначку про повернення`}
                    </Button>
                )}
                {offered.includes("setAside") && (
                    <Button block variant="secondary" icon={CircleSlash} onClick={() => onOpen("setAside")}>
                        {t`Не розглядати звернення`}
                    </Button>
                )}
                {offered.includes("reopen") && (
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
