import signingVerifyImage from "@/features/help/images/uk/signing-verify.webp";
import { Code, Figure, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-verify" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Steps>
                <li>
                    Відкрийте <Ui>Підписання</Ui> → вкладка <Ui>Перевірити</Ui>.
                </li>
                <li>
                    Перетягніть підписаний файл (<Code>*.p7s</Code>, <Code>*.pdf</Code>, <Code>*.xml</Code>, <Code>*.asics</Code>,{" "}
                    <Code>*.asice</Code>). Для підпису «окремо від даних» додайте також оригінальний файл.
                </li>
                <li>
                    Натисніть <Ui>Перевірити</Ui>.
                </li>
                <li>
                    Якщо підписи дійсні, з'явиться «Підписи дійсні» з форматом, назвою контейнера та кількістю підписів, а для кожного
                    підпису — ПІБ підписувача, організація, РНОКПП / ЄДРПОУ, надавач, номер сертифіката і час підпису (або позначка часу).
                </li>
                <li>
                    Якщо підпис містить дані всередині, кнопка <Ui>Завантажити …</Ui> дозволяє зберегти оригінальний документ.
                </li>
                <li>Якщо перевірку не пройдено, з'явиться «Перевірку не пройдено» з поясненням причини.</li>
            </Steps>
            <Figure
                src={signingVerifyImage}
                alt="Перевірка підпису"
                caption="Перевірка підпису: додайте файл із підписом, щоб побачити, хто і коли підписав."
            />
            <p>Перевірка відбувається у Вашому браузері — файл на сервер не передається.</p>
        </>
    );
}
