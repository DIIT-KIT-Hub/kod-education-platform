import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronUp, UserPlus, X } from "lucide-react";
import { useId, useRef, useState, type ReactNode } from "react";
import type { ParticipantRole } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Segmented } from "@/shared/ui/Segmented";
import { Select } from "@/shared/ui/Select";
import { participantSearchQuery } from "@/features/documents/api/documentsApi";
import { addresseeKindNames, isAddressee } from "@/features/documents/lib/addressees";
import {
    addMember,
    addresseeMember,
    canAddSeal,
    canMoveMember,
    changeRole,
    hasExtraSeal,
    limitOf,
    limitStage,
    maxParticipants,
    maxSeals,
    membersOf,
    moveMember,
    moveStage,
    removeMember,
    type RouteMember,
    type RouteStage,
    type RouteStages,
} from "@/features/documents/lib/route";
import { AddresseeMark } from "./AddresseeMark";
import { AddresseeSearch } from "./AddresseeSearch";
import { InviteSigner } from "./InviteSigner";
import { StageLimitField } from "./StageLimitField";
import styles from "./RouteField.module.css";

/** The roles, in the order of the list. */
const roles: readonly ParticipantRole[] = ["Sign", "Seal", "Approve", "Acknowledge", "Inform"];

/** The choice of a new stage for the next person. */
const newStage = "new";

/** Whom the next step is addressed to. */
type Search = "person" | "addressee";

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
    /** Whether people without an account may be invited: to a document, never to a saved route. */
    readonly invites?: boolean;
    /** What to show of the conditions of a stage: a base route changes them, a document only shows them. */
    readonly conditionOf?: ((stage: RouteStage, index: number) => ReactNode) | undefined;
}

/**
 * The editor of a route: a search that adds people to a stage in a role, and the stages with their people. Those of one
 * stage act at the same time, the next stage opens after them. The same field makes the route of a document and a saved
 * route. Everything is done with buttons, so the keyboard and a phone do all of it.
 * @param props The props.
 * @returns The field.
 */
export function RouteField({ stages, onChange, noteOf, invites = false, conditionOf }: RouteFieldProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    // The names the buttons of a person are described by: many of them read the same.
    const nameId = useId();
    const [term, setTerm] = useState("");
    const [role, setRole] = useState<ParticipantRole>("Sign");
    const [search, setSearch] = useState<Search>("person");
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
    // The search for a seal finds only the people allowed to put it: nobody else becomes its keeper by a change of role,
    // and no position or group does.
    const otherRoles = roleOptions.filter(({ value }) => value !== "Seal");
    const sealing = role === "Seal";
    const sealFits = !sealing || canAddSeal(stages, target);
    const mode: Search = sealing ? "person" : search;

    /**
     * Adds a found person, position or group to the chosen stage.
     * @param member The person, the position or the group with the role.
     */
    function add(member: RouteMember): void {
        const number = target + 1;
        onChange(addMember(stages, member, target));
        setTerm("");
        setAnnounced(t`${member.person.fullName}: додано до етапу ${number}`);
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
        const number = next.findIndex((stage) => stage.some((item) => item.person.id === member.person.id)) + 1;
        const count = next.length;
        onChange(next);
        setAnnounced(t`${member.person.fullName}: етап ${number} з ${count}`);
        follow(member.person.id, offset);
    }

    /**
     * Takes a person off the route. The pressed button goes with them: the one now in its place takes the focus, else the
     * last one, else the search.
     * @param person The person, the position or the group.
     */
    function remove(person: RouteMember["person"]): void {
        const name = person.fullName;
        const place = people.findIndex((member) => member.person.id === person.id);
        onChange(removeMember(stages, person.id));
        setAnnounced(t`Прибрано: ${name}`);
        requestAnimationFrame(() => {
            const buttons = [...(root.current?.querySelectorAll<HTMLElement>("[data-remover]") ?? [])];
            const next = buttons[Math.min(place, buttons.length - 1)];
            (next ?? root.current?.querySelector<HTMLElement>('input[type="search"]'))?.focus();
        });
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
                                            ...stages.map((_, index) => {
                                                const number = index + 1;
                                                return { value: String(index), label: t`Етап ${number}` };
                                            }),
                                        ]}
                                    />
                                )}
                            </Field>
                        )}
                    </div>
                    {!sealing && (
                        <Segmented<Search>
                            label={t`Кого додати`}
                            value={search}
                            onChange={(value) => {
                                setSearch(value);
                                setTerm("");
                            }}
                            options={[
                                { value: "person", label: t`Людину` },
                                { value: "addressee", label: t`Посаду або групу` },
                            ]}
                        />
                    )}
                    {sealing && (
                        <p className={[layout.textSm, layout.muted].join(" ")}>
                            {sealFits
                                ? t`Пошук показує лише тих, кому дозволено накладати печатку організації.`
                                : t`На етапі може бути одна печатка, а в маршруті — не більше ${maxSeals}. Оберіть інший етап або роль.`}
                        </p>
                    )}
                    {mode === "addressee" ? (
                        <AddresseeSearch
                            taken={people.map((member) => member.person.id)}
                            onAdd={(addressee) => add(addresseeMember(addressee, role))}
                        />
                    ) : (
                        sealFits && (
                            <Field label={t`Знайти учасника`}>
                                {(ids) => (
                                    <SearchInput
                                        {...ids}
                                        labelled
                                        value={term}
                                        placeholder={t`Прізвище або пошта`}
                                        onSearch={setTerm}
                                    />
                                )}
                            </Field>
                        )
                    )}
                    {sealFits && term.length >= 2 && candidates?.length === 0 && (
                        <p className={styles.noResults} role="status">
                            {suggestions.data?.length ? t`Усіх знайдених уже додано до маршруту` : t`Нікого не знайдено`}
                        </p>
                    )}
                    {sealFits && term.length >= 2 && candidates && candidates.length > 0 && (
                        <ul className={styles.results}>
                            {candidates.map((user) => (
                                <li key={user.id}>
                                    <button type="button" onClick={() => add({ person: user, role })}>
                                        <PersonName name={user.fullName} photoId={user.photoId} meta={user.position ?? user.email} />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                    {invites && <InviteSigner people={people} onAdd={add} />}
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
                                        <h3 className={styles.stageTitle}>{t`Етап ${number}`}</h3>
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
                                                    {t`Перемістити етап ${number} вище`}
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
                                                    {t`Перемістити етап ${number} нижче`}
                                                </Button>
                                            </>
                                        )}
                                        {!full && (
                                            <Button variant="ghost" size="sm" iconOnly icon={UserPlus} onClick={() => addTo(index)}>
                                                {t`Додати учасника до етапу ${number}`}
                                            </Button>
                                        )}
                                    </span>
                                </div>
                                <ul className={styles.people}>
                                    {stage.map((member, place) => {
                                        const { person, addressee, invitee } = member;
                                        const describedBy = `${nameId}-${index}-${place}`;
                                        return (
                                            <li key={person.id} className={styles.member}>
                                                <div className={styles.person}>
                                                    {isAddressee(addressee?.kind) ? (
                                                        <AddresseeMark kind={addressee.kind} />
                                                    ) : (
                                                        <Avatar name={person.fullName} photoId={person.photoId} size="sm" decorative />
                                                    )}
                                                    <span className={styles.personText}>
                                                        <span id={describedBy} className={layout.strong}>
                                                            {person.fullName}
                                                        </span>
                                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                                            {isAddressee(addressee?.kind)
                                                                ? t(addresseeKindNames[addressee.kind])
                                                                : (person.position ?? person.email)}
                                                        </span>
                                                        {invitee && (
                                                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                                                {t`Без облікового запису · підписує за запрошенням`}
                                                            </span>
                                                        )}
                                                        {noteOf?.(member)}
                                                    </span>
                                                    <Button
                                                        variant="ghost"
                                                        size="sm"
                                                        iconOnly
                                                        icon={X}
                                                        data-remover=""
                                                        aria-describedby={describedBy}
                                                        onClick={() => remove(person)}
                                                    >
                                                        {t`Прибрати`}
                                                    </Button>
                                                </div>
                                                <div className={styles.controls}>
                                                    <Select
                                                        aria-label={t`Що має зробити ${person.fullName}`}
                                                        value={member.role}
                                                        disabled={invitee !== undefined}
                                                        onChange={(value) =>
                                                            onChange(changeRole(stages, person.id, value as ParticipantRole))
                                                        }
                                                        options={member.role === "Seal" ? roleOptions : otherRoles}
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
                                                                aria-describedby={describedBy}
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
                                                                aria-describedby={describedBy}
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
                                {hasExtraSeal(stage) && (
                                    <Alert tone="danger">{t`На етапі може бути лише одна печатка організації. Перемістіть зайву на інший етап.`}</Alert>
                                )}
                                <StageLimitField
                                    number={number}
                                    value={limitOf(stage)}
                                    onChange={(days) => onChange(limitStage(stages, index, days))}
                                />
                                {conditionOf?.(stage, index)}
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
