import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { formGaps, type FormGap } from "@/features/appeals/lib/appeals";

/** What the check says of everything that may be missing. */
const gapNames: Record<FormGap, MessageDescriptor> = {
    name: msg`Немає прізвища, імені чи по батькові`,
    address: msg`Немає адреси заявника`,
    matter: msg`Незрозуміло, про що просить заявник`,
    signature: msg`Немає підпису або дати`,
    contact: msg`Немає контакту для відповіді`,
};

/**
 * Props of {@link AppealFormCheck}.
 */
export interface AppealFormCheckProps {
    /** What is missing. */
    readonly gaps: readonly FormGap[];
    /** Called with everything that is missing now. */
    readonly onGaps: (gaps: readonly FormGap[]) => void;
    /** Whether the appeal is to be returned to the applicant. */
    readonly returns: boolean;
    /** Called when the person decides about the return. */
    readonly onReturns: (returns: boolean) => void;
}

/**
 * The check of how an appeal is drawn up. Whatever is missing never stops the registration: the appeal is only marked as one
 * to return, when the person decides so.
 * @param props The props.
 * @returns The card.
 */
export function AppealFormCheck({ gaps, onGaps, returns, onReturns }: AppealFormCheckProps) {
    const { t } = useLingui();
    return (
        <Card title={t`Перевірте оформлення`} subtitle={t`Позначте, чого бракує у звернення. Зареєструвати його можна в будь-якому разі.`}>
            <div className={layout.stack}>
                <div className={layout.stackSm}>
                    {formGaps.map((gap) => (
                        <Checkbox
                            key={gap}
                            checked={gaps.includes(gap)}
                            onChange={(event) => onGaps(event.target.checked ? [...gaps, gap] : gaps.filter((item) => item !== gap))}
                        >
                            {t(gapNames[gap])}
                        </Checkbox>
                    ))}
                </div>
                {gaps.length > 0 && (
                    <Checkbox
                        checked={returns}
                        onChange={(event) => onReturns(event.target.checked)}
                        hint={t`Кабінет позначить звернення й нагадає про строк повернення. Лист із роз'ясненнями надішліть окремо.`}
                    >
                        {t`Повернути заявнику`}
                    </Checkbox>
                )}
            </div>
        </Card>
    );
}
