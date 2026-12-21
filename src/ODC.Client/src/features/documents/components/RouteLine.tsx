import { Plural, useLingui } from "@lingui/react/macro";
import type { SavedRouteDto, SigningMode } from "@/shared/api/schema";
import { signingModeNames } from "@/shared/i18n/display";
import { Avatar } from "@/shared/ui/Avatar";
import { shortName } from "@/features/documents/lib/savedRoutes";
import styles from "./RouteLine.module.css";

/**
 * A person on the line.
 */
interface Stop {
    /** The person. */
    readonly id: string;
    /** The full name; null when nothing is known of the account any more. */
    readonly fullName: string | null;
    /** The profile photo. */
    readonly photoId: string | null;
    /** False for a person who may not sign now. */
    readonly canSign?: boolean;
}

/**
 * Props of {@link RouteLine} and {@link RouteStops}.
 */
export interface RouteLineProps {
    /** The people, in signing order. */
    readonly signers: readonly Stop[];
    /** The signing order: a sequential route is one line, the people of a parallel one stand together. */
    readonly mode: SigningMode;
}

/** How many people the small line shows before the rest becomes a number. */
const maxStops = 4;

/** How many stops the large line shows before the rest becomes a number. */
const maxNamedStops = 8;

/**
 * How many people to show: everyone while they fit, else one fewer than the limit, so the number takes the last place.
 * @param count The number of people.
 * @param limit The most places.
 * @returns The number of people to show.
 */
function shownOf(count: number, limit: number): number {
    return count > limit ? limit - 1 : count;
}

/**
 * A route at a glance, like a line of the underground: photos joined by a line sign one after another, photos laid over
 * each other sign in any order. A picture beside a text that says the same, so it is hidden from assistive technology.
 * @param props The props.
 * @returns The line.
 */
export function RouteLine({ signers, mode }: RouteLineProps) {
    const shown = shownOf(signers.length, maxStops);
    return (
        <span className={styles.line} data-mode={mode} aria-hidden="true">
            {signers.slice(0, shown).map((signer) => (
                <span key={signer.id} className={styles.stop} data-closed={signer.canSign === false || undefined}>
                    <Avatar name={signer.fullName ?? ""} photoId={signer.photoId} size="sm" decorative />
                </span>
            ))}
            {signers.length > shown && (
                <span className={styles.stop}>
                    <span className={styles.more}>+{signers.length - shown}</span>
                </span>
            )}
        </span>
    );
}

/**
 * The whole route with a name under every photo: the stops of a line for a sequential route, separate people for a
 * parallel one.
 * @param props The props.
 * @returns The list of the people.
 */
export function RouteStops({ signers, mode }: RouteLineProps) {
    const { t } = useLingui();
    const shown = shownOf(signers.length, maxNamedStops);
    const rest = signers.slice(shown);
    const names = rest.map((signer) => signer.fullName ?? t`Обліковий запис недоступний`).join(", ");
    return (
        <ol className={styles.stops} data-mode={mode}>
            {signers.slice(0, shown).map((signer) => {
                const closed = signer.canSign === false;
                return (
                    <li key={signer.id} className={styles.named} data-closed={closed || undefined}>
                        <Avatar name={signer.fullName ?? ""} photoId={signer.photoId} decorative />
                        <span className={styles.name} title={signer.fullName ?? undefined}>
                            {signer.fullName ? shortName(signer.fullName) : t`Недоступний`}
                        </span>
                        {closed && signer.fullName && <span className={styles.closed}>{t`не може підписувати`}</span>}
                    </li>
                );
            })}
            {rest.length > 0 && (
                <li className={styles.named} title={names}>
                    <span className={styles.more}>+{rest.length}</span>
                    <span className={styles.name}>{t`ще`}</span>
                </li>
            )}
        </ol>
    );
}

/**
 * How many people a saved route holds and in which order they sign.
 * @param props The props.
 * @param props.route The route.
 * @returns The text.
 */
export function RouteSummary({ route }: { readonly route: SavedRouteDto }) {
    const { t } = useLingui();
    const count = route.signers.length;
    return (
        <>
            <Plural value={count} one="# підписант" few="# підписанти" many="# підписантів" other="# підписанта" />
            {/* One signer has no order. */}
            {count > 1 && ` · ${t(signingModeNames[route.signingMode])}`}
        </>
    );
}
