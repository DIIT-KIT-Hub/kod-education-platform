import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileSignature } from "lucide-react";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { PublicHeading, PublicPage } from "@/features/external/components/PublicPage";
import styles from "@/features/external/components/PublicPage.module.css";

/**
 * The page every letter of the cabinet leads to from its footer: where the letters come from and how to tell a forged one.
 * @returns The page.
 */
export function AboutEmailsPage() {
    const { t } = useLingui();
    const info = useQuery(signingPageInfoQuery);
    return (
        <PublicPage>
            <PublicHeading title={t`Листи від кабінету`}>
                {t`Як переконатися, що лист справді надіслав кабінет організаційних документів, і що робити з підозрілим.`}
            </PublicHeading>

            <Card title={t`Звідки надходять листи`}>
                {info.isPending ? (
                    <SkeletonText lines={2} />
                ) : info.data ? (
                    <DescriptionList
                        items={[
                            [t`Адреса кабінету`, info.data.siteUrl],
                            [t`Домен відправника`, info.data.senderDomain ? `@${info.data.senderDomain}` : t`Уточніть у своєї організації`],
                        ]}
                    />
                ) : (
                    <Alert title={t`Не вдалося завантажити адреси`}>{t`Оновіть сторінку трохи пізніше.`}</Alert>
                )}
            </Card>

            <Card title={t`Ознаки справжнього листа`}>
                <ul className={styles.list}>
                    <li>{t`Адреса відправника закінчується саме доменом, указаним вище, а не схожим на нього.`}</li>
                    <li>{t`Кнопка веде на адресу кабінету. Наведіть на неї вказівник або затримайте на ній палець, щоб побачити адресу, перш ніж відкривати.`}</li>
                    <li>{t`У запрошенні підписати документ названо організацію, яка його надіслала. Сам документ і його назву показано лише після підтвердження особи.`}</li>
                </ul>
            </Card>

            <Card title={t`Чого кабінет ніколи не просить`}>
                <ul className={styles.list}>
                    <li>{t`Надіслати файл ключа або пароль до нього. Ключ зчитує сторінка підписання, і він не залишає Ваш пристрій.`}</li>
                    <li>{t`Повідомити комусь код із листа, код автентифікатора або пароль до кабінету.`}</li>
                    <li>{t`Заплатити, ввести дані картки або встановити програму.`}</li>
                </ul>
            </Card>

            <Card title={t`Якщо лист здається підозрілим`}>
                <div className={layout.stack}>
                    <p>{t`Не натискайте кнопок у ньому. Зателефонуйте людині чи організації, від імені якої він надійшов, за номером, який Ви вже знаєте, а не за вказаним у листі.`}</p>
                    <p>{t`Код запрошення можна ввести й без листа: наберіть адресу кабінету самостійно та відкрийте сторінку підписання.`}</p>
                    <div>
                        <ButtonLink to="/sign" variant="secondary" icon={FileSignature}>
                            {t`Ввести код запрошення`}
                        </ButtonLink>
                    </div>
                </div>
            </Card>
        </PublicPage>
    );
}
