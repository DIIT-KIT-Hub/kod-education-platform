import { useLingui } from "@lingui/react/macro";
import layout from "@/shared/styles/layout.module.css";

/**
 * Props of {@link ApplicantLabel}.
 */
export interface ApplicantLabelProps {
    /** The name; null when it is not shown. */
    readonly name: string | null;
    /** Whether nobody signed the appeal. */
    readonly isAnonymous: boolean;
    /** Whether the applicant's data were erased. */
    readonly isErased: boolean;
    /** Whether the reader may not see the applicant. */
    readonly isHidden: boolean;
}

/**
 * Who appealed, or why the name is not here: an anonymous appeal, erased data or a reader who may not see them.
 * @param props The props.
 * @returns The text.
 */
export function ApplicantLabel({ name, isAnonymous, isErased, isHidden }: ApplicantLabelProps) {
    const { t } = useLingui();
    if (isAnonymous) {
        return <span className={layout.muted}>{t`Без підпису`}</span>;
    }

    if (isErased) {
        return <span className={layout.muted}>{t`Заявник (дані видалено)`}</span>;
    }

    if (isHidden || name === null) {
        return <span className={layout.muted}>{t`Дані заявника приховано`}</span>;
    }

    return <>{name}</>;
}
