import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronUp, UserPlus, X } from "lucide-react";
import { useRef, useState, type ReactNode } from "react";
import type { ParticipantRole, UserLookupItemDto } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { participantSearchQuery } from "@/features/documents/api/documentsApi";
import {
    addMember,
    canMoveMember,
    changeRole,
    limitOf,
    limitStage,
    maxParticipants,
    membersOf,
    moveMember,
    moveStage,
    removeMember,
    type RouteMember,
    type RouteStages,
} from "@/features/documents/lib/route";
import { StageLimitField } from "./StageLimitField";
import styles from "./RouteField.module.css";

/**
 * The texts that name a stage by its number, built outside the component: the React Compiler renames a variable whose name
 * another one of the component has (number_1), which changes the identifier of the message, and the page then shows the
 * identifier instead of the text.
 */
const texts = {
    /** The title of a stage. */
    stage: (number: number) => msg`Етап ${number}`,
    /** The button that moves a stage up. */
    moveUp: (number: number) => msg`Перемістити етап ${number} вище`,
    /** The button that moves a stage down. */
    moveDown: (number: number) => msg`Перемістити етап ${number} нижче`,
    /** The button that adds a participant to a stage. */
    addTo: (number: number) => msg`Додати учасника до етапу ${number}`,
    /** What is announced when a person joins a stage. */
    added: (name: string, number: number) => msg`${name}: додано до етапу ${number}`,
    /** What is announced when a person moves to another stage. */
    moved: (name: string, number: number, count: number) => msg`${name}: етап ${number} з ${count}`,
};

/** The roles, in the order of the list. */
const roles: readonly ParticipantRole[] = ["Sign", "Approve", "Acknowledge", "Inform"];

/** The choice of a new stage for the next person. */
const newStage = "new";

/**
 * Props of {@link RouteField}.
 */
export interface RouteFieldProps {
    /** The stages in order. */
    readonly stages: RouteStages;
    /** Called with the changed stages. */
    readonly onChange: (stages: RouteStages) => void;
    /** What to say of a person under the name (their signature is kept). */
    readonly noteOf?: (member: RouteMember) => ReactNode;
}

/**
 * The editor of a route: a search that adds people to a stage in a role, and the stages with their people. Those of one
 * stage act at the same time, the next stage opens after them. The same field makes the route of a document and a saved
 * route. Everything is done with buttons, so the keyboard and a phone do all of it.
 * @param props The props.
 * @returns The field.
 */
export function RouteField({ stages, onChange, noteOf }: RouteFieldProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [role, setRole] = useState<ParticipantRole>("Sign");
    const [chosenStage, setStage] = useState<string>(newStage);
    // What a screen reader hears after a change: the buttons alone do not tell the new place.
    const [announced, setAnnounced] = useState("");
    const suggestions = useQuery(participantSearchQuery(term, role));
    const people = membersOf(stages);
    const candidates = suggestions.data?.filter((user) => !people.some((member) => member.person.id === user.id));
    const full = people.length >= maxParticipants;
    // The chosen stage may be gone with its last person.
    const target = chosenStage !== newStage && Number(chosenStage) < stages.length ? Number(chosenStage) : stages.length;
    const roleOptions = roles.map((value) => ({ value, label: t(participantRoleNames[value]) }));

    /**
     * Adds a found person to the chosen stage.
     * @param person The person.
     */
    function add(person: UserLookupItemDto): void {
        onChange(addMember(stages, { person, role }, target));
        setTerm("");
        setAnnounced(t(texts.added(person.fullName, target + 1)));
    }

    /**
     * Keeps the focus on what was moved: at the end of the route the pressed button switches off and its neighbour takes
     * the focus.
     * @param mover The place of the pressed button after the move.
     * @param offset -1 or 1, as pressed.
     */
    function follow(mover: string, offset: -1 | 1): void {
        requestAnimationFrame(() => {
            const buttons = [offset, -offset].map((step) =>
                root.current?.querySelector<HTMLButtonElement>(`[data-mover="${mover}"][data-step="${step}"]`),
            );
            buttons.find((button) => button && !button.disabled)?.focus();
        });
    }

    /**
     * Moves a person to the neighbouring stage.
     * @param member The person.
     * @param offset -1 or 1.
     */
    function shiftMember(member: RouteMember, offset: -1 | 1): void {
        const next = moveMember(stages, member.person.id, offset);
        const place = next.findIndex((stage) => stage.some((item) => item.person.id === member.person.id)) + 1;
        onChange(next);
        setAnnounced(t(texts.moved(member.person.fullName, place, next.length)));
        follow(member.person.id, offset);
    }

    /**
     * Moves a whole stage up or down the route.
     * @param index The stage.
     * @param offset -1 or 1.
     */
    function shiftStage(index: number, offset: -1 | 1): void {
        const from = index + 1;
        const to = from + offset;
        onChange(moveStage(stages, index, offset));
        setAnnounced(t`Етап ${from} тепер етап ${to}`);
        follow(`stage-${index + offset}`, offset);
    }

    /**
     * Makes the search add people to a stage and leads to it.
     * @param index The stage.
     */
    function addTo(index: number): void {
        setStage(String(index));
        root.current?.querySelector<HTMLInputElement>('input[type="search"]')?.focus();
    }

    return (
        <div ref={root} className={layout.stack}>
            {full ? (
                <p
                    className={[layout.textSm, layout.muted].join(" ")}
                >{t`У маршруті вже найбільша кількість учасників: ${maxParticipants}.`}</p>
            ) : (
                <>
                    <div className={styles.how}>
                        <Field label={t`Що має зробити`}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={role}
                                    onChange={(value) => setRole(value as ParticipantRole)}
                                    options={roleOptions}
                                />
                            )}
                        </Field>
                        {stages.length > 0 && (
                            <Field label={t`Куди додати`}>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        value={target < stages.length ? String(target) : newStage}
                                        onChange={setStage}
                                        options={[
                                            { value: newStage, label: t`Новий етап` },
                                            ...stages.map((_, index) => ({ value: String(index), label: t(texts.stage(index + 1)) })),
                                        ]}
                                    />
                                )}
                            </Field>
                        )}
                    </div>
                    <Field label={t`Знайти учасника`}>
                        {(ids) => (
                            <SearchInput id={ids.id} value={term} placeholder={t`Прізвище, ім'я або електронна пошта`} onSearch={setTerm} />
                        )}
                    </Field>
                    {term.length >= 2 && candidates?.length === 0 && (
                        <p className={styles.noResults} role="status">
                            {suggestions.data?.length ? t`Усіх знайдених уже додано до маршруту` : t`Нікого не знайдено`}
                        </p>
                    )}
                    {term.length >= 2 && candidates && candidates.length > 0 && (
                        <ul className={styles.results}>
                            {candidates.map((user) => (
                                <li key={user.id}>
                                    <button type="button" onClick={() => add(user)}>
                                        <PersonName name={user.fullName} photoId={user.photoId} meta={user.position ?? user.email} />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                </>
            )}

            {stages.length > 0 && (
                <ol className={styles.stages} aria-label={t`Етапи маршруту`}>
                    {stages.map((stage, index) => {
                        const number = index + 1;
                        return (
                            <li key={number} className={styles.stage}>
                                <div className={styles.stageHead}>
                                    <span className={styles.number} aria-hidden="true">
                                        {number}
                                    </span>
                                    <div className={styles.stageText}>
                                        <h3 className={styles.stageTitle}>{t(texts.stage(number))}</h3>
                                        {stage.length > 1 && (
                                            <span className={[layout.textSm, layout.muted].join(" ")}>{t`у будь-якому порядку`}</span>
                                        )}
                                    </div>
                                    <span className={styles.tools}>
                                        {stages.length > 1 && (
                                            <>
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={ChevronUp}
                                                    data-mover={`stage-${index}`}
                                                    data-step={-1}
                                                    disabled={index === 0}
                                                    onClick={() => shiftStage(index, -1)}
                                                >
                                                    {t(texts.moveUp(number))}
                                                </Button>
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={ChevronDown}
                                                    data-mover={`stage-${index}`}
                                                    data-step={1}
                                                    disabled={index === stages.length - 1}
                                                    onClick={() => shiftStage(index, 1)}
                                                >
                                                    {t(texts.moveDown(number))}
                                                </Button>
                                            </>
                                        )}
                                        {!full && (
                                            <Button variant="ghost" size="sm" iconOnly icon={UserPlus} onClick={() => addTo(index)}>
                                                {t(texts.addTo(number))}
                                            </Button>
                                        )}
                                    </span>
                                </div>
                                <ul className={styles.people}>
                                    {stage.map((member) => {
                                        const { person } = member;
                                        return (
                                            <li key={person.id} className={styles.member}>
                                                <div className={styles.person}>
                                                    <Avatar name={person.fullName} photoId={person.photoId} size="sm" decorative />
                                                    <span className={styles.personText}>
                                                        <span className={layout.strong}>{person.fullName}</span>
                                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                                            {person.position ?? person.email}
                                                        </span>
                                                        {noteOf?.(member)}
                                                    </span>
                                                    <Button
                                                        variant="ghost"
                                                        size="sm"
                                                        iconOnly
                                                        icon={X}
                                                        onClick={() => onChange(removeMember(stages, person.id))}
                                                    >
                                                        {t`Прибрати`}
                                                    </Button>
                                                </div>
                                                <div className={styles.controls}>
                                                    <Select
                                                        aria-label={t`Що має зробити ${person.fullName}`}
                                                        value={member.role}
                                                        onChange={(value) =>
                                                            onChange(changeRole(stages, person.id, value as ParticipantRole))
                                                        }
                                                        options={roleOptions}
                                                    />
                                                    {people.length > 1 && (
                                                        <span className={styles.tools}>
                                                            <Button
                                                                variant="ghost"
                                                                size="sm"
                                                                iconOnly
                                                                icon={ChevronUp}
                                                                data-mover={person.id}
                                                                data-step={-1}
                                                                disabled={!canMoveMember(stages, index, -1)}
                                                                onClick={() => shiftMember(member, -1)}
                                                            >
                                                                {t`На етап раніше`}
                                                            </Button>
                                                            <Button
                                                                variant="ghost"
                                                                size="sm"
                                                                iconOnly
                                                                icon={ChevronDown}
                                                                data-mover={person.id}
                                                                data-step={1}
                                                                disabled={!canMoveMember(stages, index, 1)}
                                                                onClick={() => shiftMember(member, 1)}
                                                            >
                                                                {t`На етап пізніше`}
                                                            </Button>
                                                        </span>
                                                    )}
                                                </div>
                                            </li>
                                        );
                                    })}
                                </ul>
                                <StageLimitField
                                    number={number}
                                    value={limitOf(stage)}
                                    onChange={(days) => onChange(limitStage(stages, index, days))}
                                />
                            </li>
                        );
                    })}
                </ol>
            )}
            <p className={layout.visuallyHidden} aria-live="polite">
                {announced}
            </p>
        </div>
    );
}
