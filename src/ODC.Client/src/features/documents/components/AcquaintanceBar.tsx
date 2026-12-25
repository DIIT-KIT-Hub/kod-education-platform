import { useLingui } from "@lingui/react/macro";
import { useId } from "react";
import { formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import styles from "./AcquaintanceBar.module.css";

/**
 * Props of {@link AcquaintanceBar}.
 */
export interface AcquaintanceBarProps {
    /** How many people acknowledged the document. */
    readonly acknowledged: number;
    /** How many were asked. */
    readonly recipients: number;
}

/**
 * How many people of a round acknowledged the document: the words and a bar.
 * @param props The props.
 * @returns The line and the bar.
 */
export function AcquaintanceBar({ acknowledged, recipients }: AcquaintanceBarProps) {
    const { t } = useLingui();
    const id = useId();
    const done = formatNumber(acknowledged);
    const all = formatNumber(recipients);
    return (
        <div className={styles.box}>
            <span id={id} className={layout.strong}>{t`Ознайомилися ${done} з ${all}`}</span>
            <progress className={styles.bar} aria-labelledby={id} value={acknowledged} max={Math.max(recipients, 1)} />
        </div>
    );
}
