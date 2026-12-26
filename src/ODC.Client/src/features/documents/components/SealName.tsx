import { useLingui } from "@lingui/react/macro";
import { insideQuotes } from "@/shared/lib/quotes";
import styles from "./DocumentSignatures.module.css";

/**
 * Props of {@link SealName}.
 */
export interface SealNameProps {
    /** The organization its certificate names. */
    readonly organization: string | null | undefined;
    /** Its code (ЄДРПОУ). */
    readonly code: string | null | undefined;
    /** Who put the seal. */
    readonly keeper: string;
}

/**
 * The seal of an organization among the signatures: whose it is and who put it, so nobody takes it for a personal signature.
 * @param props The props.
 * @returns The lines of a cell.
 */
export function SealName({ organization, code, keeper }: SealNameProps) {
    const { t } = useLingui();
    const name = insideQuotes(organization ?? "");
    return (
        <>
            <span className={styles.name}>{organization ? t`Печатка організації «${name}»` : t`Печатка організації`}</span>
            {code && <span className={styles.detail}>{t`ЄДРПОУ ${code}`}</span>}
            <span className={styles.detail}>{t`Наклав(ла) ${keeper}`}</span>
        </>
    );
}
