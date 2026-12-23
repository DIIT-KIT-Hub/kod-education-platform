import { Code, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-recovery" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Якщо телефону немає під рукою, увійдіть за одним із резервних кодів, отриманих під час прив'язки автентифікатора.</p>
            <Steps>
                <li>Введіть пошту й пароль, як зазвичай.</li>
                <li>
                    На сторінці коду натисніть <Ui>Увійти за резервним кодом</Ui>.
                </li>
                <li>
                    Введіть код у поле <Ui>Резервний код</Ui> (формат <Code>XXXX-XXXX-XXXXX</Code>) і натисніть <Ui>Увійти</Ui>.
                </li>
                <li>
                    Кожен резервний код діє один раз. Після входу створіть нові коди у профілі (див. «
                    <Ref to="profile-security">Безпека: пароль, 2FA, резервні коди</Ref>»).
                </li>
            </Steps>
            <p>Вхід за резервним кодом не запам'ятовується між закриттями браузера.</p>
        </>
    );
}
