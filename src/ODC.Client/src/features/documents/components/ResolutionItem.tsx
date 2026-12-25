import { useLingui } from "@lingui/react/macro";
import { CalendarClock, Check, CircleX, ClipboardPen, Eye, EyeOff, Forward, Signature, TriangleAlert, Undo2, Users } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import type { ResolutionAssigneeDto, ResolutionDto } from "@/shared/api/schema";
import { resolutionPartNames, resolutionPartStateNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge, type BadgeTone } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PersonName } from "@/shared/ui/PersonName";
import { resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import styles from "./Resolutions.module.css";
import { ResolutionSignatureBadge } from "./ResolutionSignatureBadge";
import { ResolutionSignatures } from "./ResolutionSignatures";
import { ResolutionStateBadge } from "./ResolutionStateBadge";
import { WorkingDaysText } from "./WorkingDaysText";

/**
 * What a dialog is open for.
 */
export type ResolutionAction =
    | { readonly kind: "create" }
    | { readonly kind: "delegate" | "due" | "assignees" | "cancel" | "sign" | "uncontrol"; readonly resolution: ResolutionDto }
    | { readonly kind: "report" | "return"; readonly resolution: ResolutionDto; readonly assignee: ResolutionAssigneeDto };

/** The look of the state of a part. */
const partTones: Record<ResolutionAssigneeDto["state"], BadgeTone> = {
    Pending: "outline",
    Reported: "inverse",
    Accepted: "success",
    Returned: "warning",
};

/**
 * Props of {@link ResolutionItem}.
 */
export interface ResolutionItemProps {
    /** Every resolution of the document the reader sees. */
    readonly items: readonly ResolutionDto[];
    /** Those under which one are shown; null for the ones that stand under none. */
    readonly parentId: string | null;
    /** Opens the dialog of an action. */
    readonly onAction: (action: ResolutionAction) => void;
}

/**
 * The resolutions that stand under one, each followed by those handed on from it.
 * @param props The props.
 * @returns The list.
 */
export function ResolutionItem({ items, parentId, onAction }: ResolutionItemProps) {
    return (
        <ul className={parentId ? styles.children : styles.tree}>
            {items
                .filter((item) => item.parentId === parentId)
                .map((item) => (
                    <li key={item.id} className={styles.node}>
                        <Resolution resolution={item} onAction={onAction} />
                        {items.some((other) => other.parentId === item.id) && (
                            <ResolutionItem items={items} parentId={item.id} onAction={onAction} />
                        )}
                    </li>
                ))}
        </ul>
    );
}

/**
 * Props of {@link Resolution}.
 */
interface ResolutionProps {
    /** The resolution. */
    readonly resolution: ResolutionDto;
    /** Opens the dialog of an action. */
    readonly onAction: (action: ResolutionAction) => void;
}

/**
 * A resolution: its author, text, last day and people, with what the reader may do.
 * @param props The props.
 * @returns The sheet.
 */
function Resolution({ resolution, onAction }: ResolutionProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const [busy, setBusy] = useState(false);
    const { author, dueAt, isControlled, cancelReason, state } = resolution;
    const authorName = author.fullName;
    const responsible = resolution.assignees.find((assignee) => assignee.part === "Responsible");
    const day = formatDay(resolution.dueOn);
    const hasReports = resolution.assignees.some((assignee) => assignee.state === "Reported");
    // The days left are counted only while the responsible person's report is awaited.
    const counting = state === "Active" && dueAt !== null && (responsible?.state === "Pending" || responsible?.state === "Returned");

    const isSigned = resolution.signatures.length > 0;
    const isChanged = isSigned && !resolution.signatures.some((signature) => signature.isCurrent);

    /**
     * Takes the resolution under control; taking it off asks for a reason first.
     */
    async function takeUnderControl(): Promise<void> {
        setBusy(true);
        await run(() => resolutionsApi.takeUnderControl(resolution.id, resolution.revision), t`Доручення взято на контроль`);
        setBusy(false);
    }

    return (
        <article id={`resolution-${resolution.id}`} className={styles.resolution} aria-label={t`Доручення, автор: ${authorName}`}>
            <header className={styles.head}>
                <PersonName name={authorName} photoId={author.photoId} meta={formatDateTime(resolution.createdAt)} />
                <span className={layout.cluster}>
                    <ResolutionStateBadge state={state} hasReports={hasReports} />
                    <ResolutionSignatureBadge isSigned={isSigned} isChanged={isChanged} />
                    {counting && <DeadlineBadge dueAt={dueAt} />}
                    {resolution.isLate && (
                        <Badge tone="warning" icon={TriangleAlert}>
                            {t`Із запізненням`}
                        </Badge>
                    )}
                    {isControlled && (
                        <Badge tone="outline" icon={Eye}>
                            {t`На контролі`}
                        </Badge>
                    )}
                </span>
            </header>
            <p className={styles.text}>{resolution.text}</p>
            {state === "Draft" && (
                <p className={styles.note}>{t`Виконавці ще не бачать цього доручення: вони отримають його після підпису автора.`}</p>
            )}
            {resolution.dueOn && <p className={styles.note}>{t`Строк: до ${day}`}</p>}
            {resolution.workingDays !== null && (counting || resolution.isLate) && (
                <p className={styles.note}>
                    <WorkingDaysText days={resolution.workingDays} late={resolution.isOverdue || resolution.isLate} />
                </p>
            )}
            {resolution.dueChanges.map((change) => {
                const before = change.previousDueOn ? formatDay(change.previousDueOn) : t`без строку`;
                const after = formatDay(change.dueOn);
                const { reason } = change;
                return (
                    <p key={change.changedAt} className={styles.note}>
                        {t`Строк змінено: ${before} → ${after}. Причина: ${reason}`}
                    </p>
                );
            })}
            {resolution.controlChanges.map((change) => {
                const by = change.by.fullName;
                const moment = formatDateTime(change.changedAt);
                const reason = change.reason ?? "";
                return (
                    <p key={change.changedAt} className={styles.note}>
                        {change.isControlled ? t`На контроль взято: ${by}, ${moment}` : t`З контролю знято: ${by}, ${moment}. Причина: ${reason}`}
                    </p>
                );
            })}
            <ResolutionSignatures resolution={resolution} />
            {state === "Cancelled" && cancelReason && <p className={styles.note}>{t`Причина скасування: ${cancelReason}`}</p>}
            <ul className={styles.assignees} aria-label={t`Виконавці доручення`}>
                {resolution.assignees.map((assignee) => (
                    <Assignee key={assignee.person.id} resolution={resolution} assignee={assignee} onAction={onAction} />
                ))}
            </ul>
            {(resolution.canDelegate || resolution.canChange || resolution.canSign) && (
                <div className={styles.actions}>
                    {resolution.canSign && (
                        <Button
                            variant={state === "Draft" || isChanged ? "primary" : "secondary"}
                            size="sm"
                            icon={Signature}
                            onClick={() => onAction({ kind: "sign", resolution })}
                        >
                            {state === "Draft" ? t`Підписати й надіслати` : t`Підписати доручення`}
                        </Button>
                    )}
                    {resolution.canDelegate && (
                        <Button variant="secondary" size="sm" icon={Forward} onClick={() => onAction({ kind: "delegate", resolution })}>
                            {t`Передати частину`}
                        </Button>
                    )}
                    {resolution.canChange && (
                        <>
                            <Button variant="ghost" size="sm" icon={CalendarClock} onClick={() => onAction({ kind: "due", resolution })}>
                                {resolution.dueOn ? t`Змінити строк` : t`Встановити строк`}
                            </Button>
                            <Button variant="ghost" size="sm" icon={Users} onClick={() => onAction({ kind: "assignees", resolution })}>
                                {t`Змінити виконавців`}
                            </Button>
                            <Button
                                variant="ghost"
                                size="sm"
                                icon={isControlled ? EyeOff : Eye}
                                busy={busy}
                                onClick={() => (isControlled ? onAction({ kind: "uncontrol", resolution }) : void takeUnderControl())}
                            >
                                {isControlled ? t`Зняти з контролю` : t`Взяти на контроль`}
                            </Button>
                            <Button variant="ghost" size="sm" icon={CircleX} onClick={() => onAction({ kind: "cancel", resolution })}>
                                {t`Скасувати доручення`}
                            </Button>
                        </>
                    )}
                </div>
            )}
        </article>
    );
}

/**
 * Props of {@link Assignee}.
 */
interface AssigneeProps extends ResolutionProps {
    /** The person's part. */
    readonly assignee: ResolutionAssigneeDto;
}

/**
 * A person of a resolution: what is asked of them, their report and the decision about it.
 * @param props The props.
 * @returns The row.
 */
function Assignee({ resolution, assignee, onAction }: AssigneeProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const run = useResolutionChange();
    const [busy, setBusy] = useState(false);
    const { person, part, state, returnReason, reportedBy } = assignee;
    const name = person.fullName;
    const substitute = reportedBy?.fullName;
    const reported = formatDateTime(assignee.reportedAt);
    const decides = resolution.canDecide && state === "Reported";
    // Nothing is awaited from whoever is only told, nor from anybody of a closed resolution who has not reported.
    const showsState = part !== "ForInformation" && (state !== "Pending" || resolution.state === "Active");

    /**
     * Accepts the report; that of the responsible person closes the resolution, so it is confirmed first.
     */
    async function accept(): Promise<void> {
        const closes = part === "Responsible";
        if (
            closes &&
            !(await confirm({
                title: t`Прийняти звіт?`,
                text: t`Доручення буде виконано й закрито. Інші виконавці вже не звітуватимуть.`,
                confirmText: t`Прийняти звіт`,
            }))
        ) {
            return;
        }

        setBusy(true);
        await run(
            () => resolutionsApi.accept(resolution.id, person.id, resolution.revision),
            closes ? t`Доручення виконано` : t`Звіт прийнято`,
        );
        setBusy(false);
    }

    return (
        <li className={styles.assignee}>
            <div className={styles.head}>
                <PersonName name={name} photoId={person.photoId} meta={assignee.position ?? undefined} size="sm" />
                <span className={layout.cluster}>
                    <span className={[layout.textSm, layout.muted].join(" ")}>{t(resolutionPartNames[part])}</span>
                    {showsState && <Badge tone={partTones[state]}>{t(resolutionPartStateNames[state])}</Badge>}
                </span>
            </div>
            {assignee.reportText && (
                <div className={styles.report}>
                    <p className={styles.text}>{assignee.reportText}</p>
                    {assignee.answers.length > 0 && (
                        <ul className={styles.answers} aria-label={t`Документи до звіту`}>
                            {assignee.answers.map((answer) => {
                                const { registrationNumber, title } = answer;
                                return (
                                    <li key={answer.documentId}>
                                        <Link className={layout.link} to={`/documents/${answer.documentId}`}>
                                            {title}
                                        </Link>{" "}
                                        <span className={layout.muted}>{t`№ ${registrationNumber}`}</span>
                                    </li>
                                );
                            })}
                        </ul>
                    )}
                    <p className={styles.note}>
                        {substitute ? t`${reported}, замість відсутньої людини відзвітував(ла) ${substitute}` : reported}
                    </p>
                </div>
            )}
            {state === "Returned" && returnReason && <p className={styles.note}>{t`Звіт повернуто: ${returnReason}`}</p>}
            {(assignee.canReport || decides) && (
                <div className={styles.actions}>
                    {assignee.canReport && (
                        <Button size="sm" icon={ClipboardPen} onClick={() => onAction({ kind: "report", resolution, assignee })}>
                            {person.id === user.id ? t`Відзвітувати` : t`Відзвітувати за: ${name}`}
                        </Button>
                    )}
                    {decides && (
                        <>
                            <Button size="sm" icon={Check} busy={busy} onClick={() => void accept()}>
                                {t`Прийняти звіт`}
                            </Button>
                            <Button
                                variant="secondary"
                                size="sm"
                                icon={Undo2}
                                disabled={busy}
                                onClick={() => onAction({ kind: "return", resolution, assignee })}
                            >
                                {t`Повернути звіт`}
                            </Button>
                        </>
                    )}
                </div>
            )}
        </li>
    );
}
