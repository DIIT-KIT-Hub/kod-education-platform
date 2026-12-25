import { Plural, useLingui } from "@lingui/react/macro";
import type { CaseRetentionKind } from "@/shared/api/schema";
import { caseRetentionKindNames } from "@/shared/i18n/display";

/**
 * Props of {@link RetentionTerm}.
 */
export interface RetentionTermProps {
    /** The kind of the retention. */
    readonly kind: CaseRetentionKind;
    /** The years, when it is counted in years. */
    readonly years: number | null;
}

/**
 * How long a case is kept, in words: «5 років», «Постійно».
 * @param props The props.
 * @returns The words.
 */
export function RetentionTerm({ kind, years }: RetentionTermProps) {
    const { t } = useLingui();
    if (kind === "Years" && years !== null) {
        return <Plural value={years} one="# рік" few="# роки" many="# років" other="# року" />;
    }

    return <>{t(caseRetentionKindNames[kind])}</>;
}
