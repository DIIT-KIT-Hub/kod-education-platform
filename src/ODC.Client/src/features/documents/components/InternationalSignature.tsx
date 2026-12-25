import { useLingui } from "@lingui/react/macro";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Checkbox } from "@/shared/ui/Checkbox";

/**
 * Props of {@link InternationalSignature}.
 */
export interface InternationalSignatureProps {
    /** Whether the document goes to recipients in the EU. */
    readonly checked: boolean;
    /** Called when the author turns it on or off. */
    readonly onChange: (checked: boolean) => void;
}

/**
 * The author's choice «Для отримувачів у ЄС»: every signature of the route is then made so that European software can read
 * it. Once chosen, it says what that gives and what the cabinet does not promise.
 * @param props The props.
 * @returns The choice.
 */
export function InternationalSignature({ checked, onChange }: InternationalSignatureProps) {
    const { t } = useLingui();
    return (
        <div className={layout.stack}>
            <Checkbox
                checked={checked}
                onChange={(event) => onChange(event.currentTarget.checked)}
                hint={t`Усі підписанти матимуть підписати ключем ECDSA або RSA. Ключ ДСТУ 4145 не підійде.`}
            >
                {t`Для отримувачів у ЄС`}
            </Checkbox>
            {checked && (
                <Alert tone="outline" title={t`Що це дає і чого не гарантує`}>
                    <p>
                        {t`Формат і алгоритми підпису зможе прочитати європейська програма перевірки, а дані для довгострокової перевірки будуть у самому файлі.`}
                    </p>
                    <p>
                        {t`Чи визнають такий підпис у ЄС кваліфікованим, залежить від довірчих списків ЄС і домовленостей між Україною та ЄС. Кабінет цього не обіцяє: уточніть вимоги в отримувача.`}
                    </p>
                </Alert>
            )}
        </div>
    );
}
