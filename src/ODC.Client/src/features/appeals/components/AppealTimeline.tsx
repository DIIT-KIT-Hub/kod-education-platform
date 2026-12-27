import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import {
    CalendarClock,
    CalendarMinus2,
    CircleCheck,
    CircleSlash,
    Eraser,
    FileCheck2,
    FileMinus2,
    FilePlus2,
    FileSymlink,
    FileX2,
    Flag,
    FlagOff,
    Forward,
    Mailbox,
    RotateCcw,
    Undo2,
    UserCheck,
    type LucideIcon,
} from "lucide-react";
import { useState } from "react";
import type { AppealActionDto, AppealActionKind } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { Timeline, TimelineItem } from "@/shared/ui/Timeline";
import styles from "./appeals.module.css";

/** How many steps are shown at once. */
const pageSize = 10;

/** The steps: what they say and their pictures. */
const steps: Record<AppealActionKind, { readonly title: MessageDescriptor; readonly icon: LucideIcon }> = {
    Registered: { title: msg({ message: "Звернення зареєстровано", context: "appeal-history" }), icon: Mailbox },
    Assigned: { title: msg({ message: "Призначення змінено", context: "appeal-history" }), icon: UserCheck },
    Extended: { title: msg({ message: "Строк продовжено", context: "appeal-history" }), icon: CalendarClock },
    Shortened: { title: msg({ message: "Строк скорочено", context: "appeal-history" }), icon: CalendarMinus2 },
    ReturnPlanned: { title: msg({ message: "Позначено, що звернення треба повернути", context: "appeal-history" }), icon: Flag },
    ReturnUnplanned: { title: msg({ message: "Позначку про повернення знято", context: "appeal-history" }), icon: FlagOff },
    Returned: { title: msg({ message: "Звернення повернуто заявнику", context: "appeal-history" }), icon: Undo2 },
    SetAside: { title: msg({ message: "Вирішено не розглядати звернення", context: "appeal-history" }), icon: CircleSlash },
    Redirected: { title: msg({ message: "Переслано за належністю", context: "appeal-history" }), icon: Forward },
    AnswerLinked: { title: msg({ message: "Обрано документ-відповідь", context: "appeal-history" }), icon: FileSymlink },
    AnswerUnlinked: { title: msg({ message: "Документ-відповідь прибрано", context: "appeal-history" }), icon: FileX2 },
    Answered: { title: msg({ message: "Відповідь підписано", context: "appeal-history" }), icon: FileCheck2 },
    Closed: { title: msg({ message: "Звернення закрито", context: "appeal-history" }), icon: CircleCheck },
    Reopened: { title: msg({ message: "Повернуто до роботи", context: "appeal-history" }), icon: RotateCcw },
    FileLinked: { title: msg({ message: "Додано документ", context: "appeal-history" }), icon: FilePlus2 },
    FileUnlinked: { title: msg({ message: "Документ прибрано", context: "appeal-history" }), icon: FileMinus2 },
    Erased: { title: msg({ message: "Персональні дані видалено", context: "appeal-history" }), icon: Eraser },
};

/**
 * What happened to an appeal, the newest first.
 * @param props The steps in the order they were made.
 * @returns The card.
 */
export function AppealTimeline({ actions }: { readonly actions: readonly AppealActionDto[] }) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const shown = pageOf([...actions].reverse(), page, pageSize);
    return (
        <Card title={t`Історія звернення`} subtitle={t`Спочатку найновіше.`}>
            <Timeline>
                {shown.items.map((action) => (
                    <Step key={action.id} action={action} />
                ))}
            </Timeline>
            <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
        </Card>
    );
}

/**
 * A step of the history.
 * @param props The step.
 * @returns The item.
 */
function Step({ action }: { readonly action: AppealActionDto }) {
    const { t } = useLingui();
    const { title, icon } = steps[action.kind];
    const day = action.day ? formatDay(action.day) : "";
    const dayTexts: Partial<Record<AppealActionKind, string>> = {
        Extended: t`Новий строк: до ${day}`,
        Shortened: t`Новий строк: до ${day}`,
        ReturnPlanned: t`Повернути до ${day}`,
    };
    return (
        <TimelineItem state="done" marker={<Icon icon={icon} size="sm" />}>
            {/* Separate children: the circle stands beside the first one, the title, not in the middle of the whole step. */}
            <span className={layout.strong}>{t(title)}</span>
            {day && <span className={layout.textSm}>{dayTexts[action.kind] ?? day}</span>}
            {action.note && <p className={[styles.text, layout.textSm].join(" ")}>{action.note}</p>}
            {action.actor && <PersonName name={action.actor.fullName} photoId={action.actor.photoId} />}
            <time dateTime={action.at} className={[layout.textXs, layout.muted].join(" ")}>
                {formatDateTime(action.at)}
            </time>
        </TimelineItem>
    );
}
