import { Plural, useLingui } from "@lingui/react/macro";
import {
    BadgeCheck,
    Ban,
    BookOpenCheck,
    Hourglass,
    MessageSquareText,
    Send,
    Stamp,
    UserCheck,
    Users,
    X,
    type LucideIcon,
} from "lucide-react";
import { useRef, useState } from "react";
import type { DocumentDetailsDto, DocumentParticipantDto, DocumentStageDto, ParticipantRole, SignerStatus } from "@/shared/api/schema";
import { participantDecisionNames, participantRoleNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { matchesWords, pageOf } from "@/shared/lib/pagedList";
import { revealTop } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Timeline, TimelineItem, type TimelineState } from "@/shared/ui/Timeline";
import { isBlocking } from "@/features/documents/lib/route";
import { describeConditions } from "@/features/documents/lib/stageConditions";
import { ActedFor } from "./ActedFor";
import { ExternalInvitation } from "./ExternalInvitation";
import { StageAddressees } from "./StageAddressees";
import { SkippedStages } from "./SkippedStages";
import { StageDeadline, WaitingDays } from "./StageDeadline";
import styles from "./SigningRoute.module.css";

/** How many people the route shows at once. */
const pageSize = 10;

/** The marks of what the participants did: the people of a stage have no order, so no numbers. */
const decisionIcons: Record<SignerStatus, LucideIcon> = {
    Pending: Hourglass,
    Signed: BadgeCheck,
    Rejected: X,
    Approved: Stamp,
    Acknowledged: BookOpenCheck,
    Informed: Send,
    Superseded: UserCheck,
};

/**
 * A participant with the stage they stand on.
 */
interface Step {
    /** The stage. */
    readonly stage: DocumentStageDto;
    /** The person. */
    readonly participant: DocumentParticipantDto;
}

/**
 * Whether the document waits for this person now.
 * @param step The person on their stage.
 * @returns True while their stage is open and they have not acted.
 */
function isAwaited({ stage, participant }: Step): boolean {
    return stage.isCurrent && participant.status === "Pending" && isBlocking(participant.role);
}

/**
 * The state of a person on the timeline.
 * @param step The person on their stage.
 * @returns The state.
 */
function stateOf(step: Step): TimelineState {
    switch (step.participant.status) {
        case "Pending":
            return isAwaited(step) ? "current" : "pending";
        case "Rejected":
            return "failed";
        default:
            return "done";
    }
}

/**
 * The people of a page with their stages again. A stage addressed only to positions or groups holds nobody until the
 * document reaches it: it stands after the person before it.
 * @param stages The stages of the document.
 * @param steps The people of the page in route order.
 * @param empty Whether to show the stages that hold nobody yet (not among the results of a search).
 * @param first Whether it is the first page.
 * @returns The stages of the page.
 */
function byStage(
    stages: readonly DocumentStageDto[],
    steps: readonly Step[],
    empty: boolean,
    first: boolean,
): { readonly stage: DocumentStageDto; readonly steps: Step[] }[] {
    const groups: { readonly stage: DocumentStageDto; readonly steps: Step[] }[] = [];
    let follows = first;
    for (const stage of stages) {
        const people = steps.filter((step) => step.stage.number === stage.number);
        if (stage.participants.length > 0) {
            follows = people.at(-1)?.participant === stage.participants.at(-1);
        }

        if (people.length > 0 || (stage.participants.length === 0 && empty && follows)) {
            groups.push({ stage, steps: people });
        }
    }

    return groups;
}

/**
 * How many steps a route asks for and how many are done: a position or a group is one step, whoever of it acts.
 * @param stages The stages.
 * @returns The two numbers.
 */
function progressOf(stages: readonly DocumentStageDto[]): { readonly asked: number; readonly done: number } {
    const steps = new Map<string, boolean>();
    for (const stage of stages) {
        for (const addressee of stage.addressees.filter(({ role }) => isBlocking(role))) {
            steps.set(addressee.id, false);
        }

        for (const participant of stage.participants.filter(({ role }) => isBlocking(role))) {
            const key = participant.addressId ?? participant.userId;
            const done = participant.status !== "Pending" && participant.status !== "Rejected";
            steps.set(key, done || steps.get(key) === true);
        }
    }

    return { asked: steps.size, done: [...steps.values()].filter(Boolean).length };
}

/**
 * The route of a document by stages: who takes part, what is asked of them and what each has done. A long route is read
 * page by page and searched by name; it opens where the document stands now (whoever refused it, else the first it waits for).
 * @param props The document.
 * @returns The card.
 */
export function SigningRoute({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const card = useRef<HTMLElement>(null);
    const [term, setTerm] = useState("");
    // Null until the person turns a page: the route follows the document then.
    const [chosen, setChosen] = useState<number | null>(null);
    const stagesCount = document.stages.length;
    const steps: Step[] = document.stages.flatMap((stage) => stage.participants.map((participant) => ({ stage, participant })));
    const { asked: askedCount, done: doneCount } = progressOf(document.stages);
    const rejected = document.status === "Rejected";

    /**
     * What is asked of a person now.
     * @param role Their role.
     * @returns The text.
     */
    const awaitedOf = (role: ParticipantRole): string => {
        switch (role) {
            case "Sign":
                return t`Очікується підпис`;
            case "Seal":
                return t`Очікується печатка організації`;
            case "Approve":
                return t`Очікується погодження`;
            default:
                return t`Очікується ознайомлення`;
        }
    };

    /**
     * What a person had no time to do before the route stopped.
     * @param role Their role.
     * @returns The text.
     */
    const missedOf = (role: ParticipantRole): string => {
        switch (role) {
            case "Sign":
                return t`Не підписано`;
            case "Seal":
                return t`Печатку не накладено`;
            case "Approve":
                return t`Не погоджено`;
            case "Acknowledge":
                return t`Не ознайомлено`;
            default:
                return t`Копію не надіслано`;
        }
    };

    /**
     * What the document waits for from a person, or did not get.
     * @param step The person on their stage.
     * @returns The text.
     */
    const statusOf = (step: Step): string => {
        const { role, status } = step.participant;
        if (status === "Superseded" && step.participant.actedBy) {
            const { actedBy } = step.participant;
            return t`Виконано іншим учасником: ${actedBy}`;
        }

        if (status === "Signed" && role === "Seal") {
            return t`Печатку накладено`;
        }

        if (status !== "Pending") {
            return t(participantDecisionNames[status]);
        }

        if (document.status === "Draft") {
            return t`Ще не надіслано`;
        }

        if (document.status === "InSigning" && !isAwaited(step)) {
            return role === "Inform" ? t`Отримає копію, коли відкриється етап` : t`Очікує своєї черги`;
        }

        return document.status === "InSigning" ? awaitedOf(role) : missedOf(role);
    };

    /**
     * Where a stage stands.
     * @param stage The stage.
     * @returns The badge, or nothing while the document is not on its route.
     */
    const stageBadge = (stage: DocumentStageDto) => {
        if (stage.isCurrent) {
            return (
                <Badge tone="inverse" dot>
                    {t`Зараз`}
                </Badge>
            );
        }

        const done =
            document.status !== "Draft" &&
            stage.participants.length > 0 &&
            stage.participants.every((participant) => participant.status !== "Pending" && participant.status !== "Rejected");
        return done && <Badge tone="outline">{t`Завершено`}</Badge>;
    };

    const found = term
        ? steps.filter(({ participant }) =>
              matchesWords(`${participant.fullName} ${participant.position ?? ""} ${participant.actedBy ?? ""}`, term),
          )
        : steps;
    const standing = term ? 0 : steps.findIndex((step) => step.participant.status === "Rejected" || isAwaited(step));
    const shown = pageOf(found, chosen ?? Math.floor(Math.max(standing, 0) / pageSize) + 1, pageSize);

    return (
        <Card
            ref={card}
            title={t`Маршрут документа`}
            subtitle={
                stagesCount > 0 && (
                    <>
                        {stagesCount > 1 ? (
                            <Plural value={stagesCount} one="# етап" few="# етапи" many="# етапів" other="# етапу" />
                        ) : (
                            steps.length > 1 && t`у будь-якому порядку`
                        )}
                        {document.status !== "Draft" && (stagesCount > 1 || steps.length > 1) && " · "}
                        {document.status !== "Draft" && t`виконано ${doneCount} з ${askedCount}`}
                    </>
                )
            }
        >
            {steps.length > pageSize && (
                <div className={styles.search}>
                    <SearchInput
                        value={term}
                        placeholder={t`Прізвище, ім'я або посада`}
                        onSearch={(next) => {
                            setTerm(next);
                            setChosen(null);
                        }}
                    />
                </div>
            )}
            {stagesCount === 0 ? (
                <EmptyState
                    icon={Users}
                    title={t`Учасників не додано`}
                    text={document.actions.canEdit ? t`Відредагуйте документ, щоб додати їх і надіслати його за маршрутом.` : undefined}
                />
            ) : term && found.length === 0 ? (
                <p className={layout.muted} role="status">
                    {t`Нікого не знайдено`}
                </p>
            ) : (
                <ol className={styles.stages}>
                    {byStage(document.stages, shown.items, !term, shown.page === 1).map(({ stage, steps: people }) => {
                        const number = stage.number;
                        const rules = describeConditions(stage.conditions, t);
                        return (
                            <li
                                key={number}
                                className={styles.stage}
                                data-framed={stagesCount > 1 || undefined}
                                data-current={(stagesCount > 1 && stage.isCurrent) || undefined}
                                aria-current={stage.isCurrent ? "step" : undefined}
                            >
                                {/* A single stage has no order to tell. */}
                                {stagesCount > 1 && (
                                    <div className={styles.head}>
                                        <h3 className={styles.title}>{t`Етап ${number}`}</h3>
                                        {stageBadge(stage)}
                                    </div>
                                )}
                                {rules && <p className={[layout.textSm, layout.muted].join(" ")}>{t`Етап з умовою: ${rules}`}</p>}
                                <StageDeadline document={document} stage={stage} />
                                <StageAddressees stage={stage} />
                                <Timeline unordered>
                                    {people.map((step) => {
                                        const { participant } = step;
                                        return (
                                            <TimelineItem
                                                key={participant.userId}
                                                state={stateOf(step)}
                                                marker={<Icon icon={decisionIcons[participant.status]} size="sm" />}
                                            >
                                                <PersonName
                                                    name={participant.fullName}
                                                    photoId={participant.photoId}
                                                    meta={participant.position ?? undefined}
                                                />
                                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                                    {`${t(participantRoleNames[participant.role])} · ${statusOf(step)}`}
                                                    <WaitingDays since={participant.waitingSince} />
                                                    {participant.decidedAt && ` · ${formatDateTime(participant.decidedAt)}`}
                                                </span>
                                                {participant.external && (
                                                    <ExternalInvitation
                                                        documentId={document.id}
                                                        name={participant.fullName}
                                                        external={participant.external}
                                                    />
                                                )}
                                                {participant.actedBy && participant.status !== "Superseded" && (
                                                    <ActedFor actor={participant.actedBy} absent={participant.fullName} />
                                                )}
                                                {/* While the document is rejected, the reason stands at the top of the card. */}
                                                {participant.comment && !(rejected && participant.status === "Rejected") && (
                                                    <Alert
                                                        tone="outline"
                                                        icon={participant.status === "Rejected" ? Ban : MessageSquareText}
                                                    >
                                                        <p className={styles.comment}>{participant.comment}</p>
                                                    </Alert>
                                                )}
                                            </TimelineItem>
                                        );
                                    })}
                                </Timeline>
                            </li>
                        );
                    })}
                </ol>
            )}
            <SkippedStages stages={document.skippedStages} />
            <Pager
                page={shown.page}
                pageSize={pageSize}
                totalCount={shown.totalCount}
                onPage={(page) => {
                    setChosen(page);
                    revealTop(card.current);
                }}
            />
        </Card>
    );
}
