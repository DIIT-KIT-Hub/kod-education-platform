import { Plural, useLingui } from "@lingui/react/macro";
import type { ParticipantRole, RouteSourceKind, SavedRouteDto } from "@/shared/api/schema";
import { Avatar } from "@/shared/ui/Avatar";
import { isAddressee } from "@/features/documents/lib/addressees";
import { peopleOf } from "@/features/documents/lib/savedRoutes";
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
 * @returns The picture.
 */
function StopMark({ stop }: { readonly stop: Stop }) {
    return isAddressee(stop.sourceKind) ? (
        <AddresseeMark kind={stop.sourceKind} size="sm" />
    ) : (
        <Avatar name={stop.fullName ?? ""} photoId={stop.photoId} size="sm" decorative />
    );
}

/**
 * Props of {@link RouteLine}.
 */
export interface RouteLineProps {
    /** The stages in order: the people of one stage stand together, a line leads to the next stage. */
    readonly stages: readonly (readonly Stop[])[];
}

/** How many people the small line shows before the rest becomes a number. */
const maxStops = 4;

/**
 * The stages as far as there is room: everyone while they fit, else one fewer than the limit, so the number of the others
 * takes the last place.
 * @param stages The stages.
 * @returns The stages to show and how many people are left out.
 */
function cut(stages: RouteLineProps["stages"]): { readonly shown: Stop[][]; readonly rest: number } {
    const people = stages.flat();
    const count = people.length > maxStops ? maxStops - 1 : people.length;
    const shown: Stop[][] = [];
    let room = count;
    for (const stage of stages) {
        const part = stage.slice(0, room);
        room -= part.length;
        if (part.length > 0) {
            shown.push(part);
        }
    }

    return { shown, rest: people.length - count };
}

/**
 * A route at a glance, like a line of the underground: a line joins the stages, photos laid over each other act at the
 * same time. A picture beside a text that says the same, so it is hidden from assistive technology.
 * @param props The props.
 * @returns The line.
 */
export function RouteLine({ stages }: RouteLineProps) {
    const { shown, rest } = cut(stages);
    return (
        <span className={styles.line} aria-hidden="true">
            {shown.map((stage) => (
                <span key={stage[0] && keyOf(stage[0])} className={styles.station}>
                    {stage.map((person) => (
                        <span key={keyOf(person)} className={styles.stop} data-closed={person.canTakePart === false || undefined}>
                            <StopMark stop={person} />
                        </span>
                    ))}
                </span>
            ))}
            {rest > 0 && (
                <span className={styles.station}>
                    <span className={styles.more}>+{rest}</span>
                </span>
            )}
        </span>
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
