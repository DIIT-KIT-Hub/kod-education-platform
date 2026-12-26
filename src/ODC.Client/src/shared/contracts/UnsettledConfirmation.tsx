import { useLingui } from "@lingui/react/macro";
import { useId } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Checkbox } from "@/shared/ui/Checkbox";

/**
 * Props of {@link UnsettledConfirmation}.
 */
export interface UnsettledConfirmationProps {
    /** Whether the person confirmed. */
    readonly agreed: boolean;
    /** Whether they tried to go on without confirming. */
    readonly missing: boolean;
    /** Tells the choice. */
    readonly onAgree: (agreed: boolean) => void;
}

/**
 * Asks whoever closes a contract to confirm that its disagreements stay unsettled.
 * @param props The props.
 * @returns The warning with the check box.
 */
export function UnsettledConfirmation({ agreed, missing, onAgree }: UnsettledConfirmationProps) {
    const { t } = useLingui();
    const problem = useId();
    return (
        <Alert tone="outline" title={t`Розбіжності не врегульовано`}>
            <div className={layout.stackSm}>
                <p>{t`До договору є протокол розбіжностей, якого сторони ще не узгодили.`}</p>
                <Checkbox
                    checked={agreed}
                    aria-invalid={missing || undefined}
                    aria-describedby={missing ? problem : undefined}
                    onChange={(event) => onAgree(event.target.checked)}
                >
                    {t`Позначити договір попри розбіжності`}
                </Checkbox>
                {missing && (
                    <p id={problem} role="alert">
                        {t`Підтвердьте, що договір треба закрити.`}
                    </p>
                )}
            </div>
        </Alert>
    );
}
