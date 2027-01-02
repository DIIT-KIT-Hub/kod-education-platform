import { useLingui } from "@lingui/react/macro";
import type { EuropeanCheckDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import styles from "./ImportedSignatures.module.css";

/**
 * What the report of EU DSS concluded about an imported signature by the trusted lists of the EU, in the report's own terms: no
 * badge and no colour of a verdict, since the cabinet neither makes nor confirms this conclusion.
 * @param props The check.
 * @returns The conclusion, or that the check was not made.
 */
export function EuropeanCheck({ check }: { readonly check: EuropeanCheckDto }) {
    const { t } = useLingui();
    const indication = check.indication ?? "";
    if (check.state === "NotMade") {
        return (
            <p className={[layout.textSm, layout.muted].join(" ")}>{t`Перевірку за списками довіри ЄС не виконано.`}</p>
        );
    }

    return (
        <div className={styles.european}>
            <p className={layout.textSm}>{t`За списками довіри ЄС звіт перевірки визначив: ${indication}`}</p>
            <DescriptionList
                items={[
                    [t`Уточнення у звіті`, check.subIndication],
                    [t`Кваліфікація за звітом`, check.qualification],
                    [t`Формат і рівень за звітом`, check.level],
                    [t`Час підписання за звітом`, check.signedAt && formatDateTime(check.signedAt)],
                ]}
            />
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Це висновок засобу перевірки EU DSS, наведений його термінами. Результат перевірки самого кабінету вказано вище, і цей висновок його не змінює.`}
            </p>
        </div>
    );
}
