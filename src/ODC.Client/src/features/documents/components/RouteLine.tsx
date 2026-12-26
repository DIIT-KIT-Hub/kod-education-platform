import { Plural, useLingui } from "@lingui/react/macro";
import type { ParticipantRole, RouteSourceKind, SavedRouteDto } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { isAddressee } from "@/features/documents/lib/addressees";
import { peopleOf, shortName } from "@/features/documents/lib/savedRoutes";
import { AddresseeMark } from "./AddresseeMark";
import styles from "./RouteLine.module.css";

/**
 * A person on the line.
 */
export interface Stop {
    /** The person. */
    readonly id: string;
    /** The full name; null when nothing is known of the account any more. */
    readonly fullName: string | null;
    /** The profile photo. */
    readonly photoId: string | null;
    /** What the route asks of them. */
    readonly role: ParticipantRole;
    /** False for a person who may not take part now. */
    readonly canTakePart?: boolean;
    /** What stands in the place; a person when left out. */
    readonly sourceKind?: RouteSourceKind | undefined;
    /** The role of a position: the same unit may stand on the route with several of them. */
    readonly roleId?: string | null | undefined;
}

/**
 * By what the places of a route are told apart.
 * @param stop The person, the position or the group.
 * @returns The key.
 */
function keyOf({ id, roleId }: Stop): string {
    return roleId ? `${id}:${roleId}` : id;
}

/**
 * The photo of a person, or the picture of a position or a group.
 * @param props The props.
 * @param props.stop The place of the route.
 * @param props.small Whether it stands on the small line.
 * @returns The picture.
 */
function StopMark({ stop, small }: { readonly stop: Stop; readonly small?: boolean }) {
    const size = small ? "sm" : "md";
    return isAddressee(stop.sourceKind) ? (
        <AddresseeMark kind={stop.sourceKind} size={size} />
    ) : (
        <Avatar name={stop.fullName ?? ""} photoId={stop.photoId} size={size} decorative />
    );
}

/**
 * Props of {@link RouteLine} and {@link RouteStops}.
 */
export interface RouteLineProps {
    /** The stages in order: the people of one stage stand together, a line leads to the next stage. */
    readonly stages: readonly (readonly Stop[])[];
}

/** How many people the small line shows before the rest becomes a number. */
const maxStops = 4;

/** How many people the large line shows before the rest becomes a number. */
const maxNamedStops = 8;

/**
 * The stages as far as there is room: everyone while they fit, else one fewer than the limit, so the number of the others
 * takes the last place.
 * @param stages The stages.
 * @param limit The most places.
 * @returns The stages to show and the people left out.
 */
function cut(stages: RouteLineProps["stages"], limit: number): { readonly shown: Stop[][]; readonly rest: Stop[] } {
    const people = stages.flat();
    const count = people.length > limit ? limit - 1 : people.length;
    const shown: Stop[][] = [];
    let room = count;
    for (const stage of stages) {
        const part = stage.slice(0, room);
        room -= part.length;
        if (part.length > 0) {
            shown.push(part);
        }
    }

    return { shown, rest: people.slice(count) };
}

/**
 * A route at a glance, like a line of the underground: a line joins the stages, photos laid over each other act at the
 * same time. A picture beside a text that says the same, so it is hidden from assistive technology.
 * @param props The props.
 * @returns The line.
 */
export function RouteLine({ stages }: RouteLineProps) {
    const { shown, rest } = cut(stages, maxStops);
    return (
        <span className={styles.line} aria-hidden="true">
            {shown.map((stage) => (
                <span key={stage[0] && keyOf(stage[0])} className={styles.station}>
                    {stage.map((person) => (
                        <span key={keyOf(person)} className={styles.stop} data-closed={person.canTakePart === false || undefined}>
                            <StopMark stop={person} small />
                        </span>
                    ))}
                </span>
            ))}
            {rest.length > 0 && (
                <span className={styles.station}>
                    <span className={styles.more}>+{rest.length}</span>
                </span>
            )}
        </span>
    );
}

/**
 * The whole route by stages, with a name and a role beside every photo.
 * @param props The props.
 * @returns The list of the stages.
 */
export function RouteStops({ stages }: RouteLineProps) {
    const { t } = useLingui();
    const { shown, rest } = cut(stages, maxNamedStops);
    const nobodyKnown = t`Обліковий запис недоступний`;
    const names = rest.map((person) => person.fullName ?? nobodyKnown).join(", ");
    return (
        <ol className={styles.stages}>
            {shown.map((stage, index) => {
                const number = index + 1;
                return (
                    <li key={number} className={styles.stage}>
                        {/* A single stage has no order to tell. */}
                        {stages.length > 1 && <span className={styles.stageName}>{t`Етап ${number}`}</span>}
                        <ul className={styles.people}>
                            {stage.map((person) => {
                                const closed = person.canTakePart === false;
                                // Only a person's name is cut to the initial.
                                const name = isAddressee(person.sourceKind)
                                    ? person.fullName
                                    : person.fullName && shortName(person.fullName);
                                return (
                                    <li key={keyOf(person)} className={styles.named} data-closed={closed || undefined}>
                                        <StopMark stop={person} />
                                        <span className={styles.about}>
                                            <span className={styles.name} title={person.fullName ?? undefined}>
                                                {name || t`Недоступний`}
                                            </span>
                                            <span className={styles.role}>{t(participantRoleNames[person.role])}</span>
                                            {closed && person.fullName && <span className={styles.closed}>{t`не може взяти участь`}</span>}
                                        </span>
                                    </li>
                                );
                            })}
                        </ul>
                    </li>
                );
            })}
            {rest.length > 0 && (
                <li className={styles.others} title={names}>
                    <span className={styles.more}>+{rest.length}</span>
                    <span className={styles.name}>{t`ще`}</span>
                    <span className={layout.visuallyHidden}>{names}</span>
                </li>
            )}
        </ol>
    );
}

/**
 * How many people a saved route holds and in how many stages they act.
 * @param props The props.
 * @param props.route The route.
 * @returns The text.
 */
export function RouteSummary({ route }: { readonly route: SavedRouteDto }) {
    const { t } = useLingui();
    const count = peopleOf(route).length;
    const stages = route.stages.length;
    return (
        <>
            <Plural value={count} one="# учасник" few="# учасники" many="# учасників" other="# учасника" />
            {/* One person has no order. */}
            {count > 1 && " · "}
            {count > 1 &&
                (stages > 1 ? (
                    <Plural value={stages} one="# етап" few="# етапи" many="# етапів" other="# етапу" />
                ) : (
                    t`у будь-якому порядку`
                ))}
        </>
    );
}
