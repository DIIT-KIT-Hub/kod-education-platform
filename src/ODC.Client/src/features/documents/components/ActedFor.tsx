import { Trans } from "@lingui/react/macro";
import layout from "@/shared/styles/layout.module.css";

/**
 * Who acted in whose place, as the document keeps it.
 * @param props The props.
 * @param props.actor The substitute.
 * @param props.absent The absent participant.
 * @returns The line.
 */
export function ActedFor({ actor, absent }: { readonly actor: string; readonly absent: string }) {
    return (
        <span className={[layout.textSm, layout.muted].join(" ")}>
            <Trans>
                {actor} за: {absent} (заміщення)
            </Trans>
        </span>
    );
}
