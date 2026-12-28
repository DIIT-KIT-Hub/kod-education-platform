import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CreditCard, FileSignature, KeyRound, MessageSquareLock, RotateCw } from "lucide-react";
import type { ReactNode } from "react";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import { Alert } from "@/shared/ui/Alert";
import { BrandMark } from "@/shared/ui/Brand";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Icon } from "@/shared/ui/Icon";
import { Skeleton, SkeletonGroup } from "@/shared/ui/Skeleton";
import { HomeLink, PublicHeading, PublicPage } from "@/features/external/components/PublicPage";
import styles from "./AboutEmailsPage.module.css";

/**
 * The number that joins a place of the sample letter with the sign it shows. The list numbers its signs for a screen reader.
 * @param props The number.
 * @returns The mark.
 */
function Mark({ children }: { readonly children: number }) {
    return (
        <span className={styles.mark} aria-hidden="true">
            {children}
        </span>
    );
}

/**
 * Props of {@link SampleLetter}.
 */
interface SampleLetterProps {
    /** The domain the letters come from, when it is known. */
    readonly domain: string | null;
    /** The address of the cabinet, when it is known. */
    readonly site: string | null;
}

/**
 * A letter of the cabinet as a picture: each number stands at the place where its sign is looked for. Nothing in it acts.
 * @param props The props.
 * @returns The picture.
 */
function SampleLetter({ domain, site }: SampleLetterProps) {
    const { t } = useLingui();
    return (
        <figure className={styles.letter}>
            <figcaption className={styles.caption}>{t`Зразок листа`}</figcaption>
            <dl className={styles.head}>
                <div>
                    <dt>{t`Від`}</dt>
                    <dd>
                        <span>
                            {t`КОД`} <span className={styles.address}>{`<…@${domain ?? "…"}>`}</span>
                        </span>
                        <Mark>{1}</Mark>
                    </dd>
                </div>
                <div>
                    <dt>{t`Тема`}</dt>
                    <dd>{t`Документ чекає на Ваш підпис`}</dd>
                </div>
            </dl>
            <div className={styles.body}>
                <span className={styles.brand}>
                    <BrandMark compact /> {t`КОД`}
                </span>
                <strong>{t`Документ чекає на Ваш підпис`}</strong>
                <dl className={styles.facts}>
                    <div>
                        <dt>{t`Організація`}</dt>
                        <dd>
                            <span>{t`Назва Вашої організації`}</span>
                            <Mark>{3}</Mark>
                        </dd>
                    </div>
                </dl>
                <div className={styles.act}>
                    <span className={styles.button}>{t`Відкрити документ`}</span>
                    <Mark>{2}</Mark>
                </div>
                <span className={styles.target}>{`${site ?? "…"}/…`}</span>
            </div>
        </figure>
    );
}

/**
 * Props of {@link Sign}.
 */
interface SignProps {
    /** Its number in the sample letter. */
    readonly number: number;
    /** What to look at. */
    readonly title: string;
    /** What must stand there, letter by letter. */
    readonly value?: ReactNode;
    /** How to check it. */
    readonly children: string;
}

/**
 * One sign of a genuine letter.
 * @param props The props.
 * @returns The item of the list.
 */
function Sign({ number, title, value, children }: SignProps) {
    return (
        <li className={styles.sign}>
            <Mark>{number}</Mark>
            <div>
                <h3>{title}</h3>
                {value}
                <p>{children}</p>
            </div>
        </li>
    );
}

/**
 * The page every letter of the cabinet leads to from its footer: a sample letter with the places to compare, what the cabinet
 * never asks for and what to do with a letter that does not match.
 * @returns The page.
 */
export function AboutEmailsPage() {
    const { t } = useLingui();
    const info = useQuery(signingPageInfoQuery);
    const waiting = (
        <SkeletonGroup>
            <Skeleton width="14rem" height="1.5rem" />
        </SkeletonGroup>
    );

    /**
     * What a letter is compared with, once it is known.
     * @param text The text.
     * @returns The line, its place while it loads, or nothing.
     */
    function expected(text: string | undefined): ReactNode {
        if (text) {
            return <p className={styles.value}>{text}</p>;
        }

        return info.isPending ? waiting : undefined;
    }

    const domain = info.data?.senderDomain;
    return (
        <PublicPage home wide>
            <PublicHeading title={t`Чи справді цей лист від кабінету?`}>
                {t`Порівняйте його зі зразком. Якщо хоча б одна ознака не збігається, нічого в листі не натискайте.`}
            </PublicHeading>

            {!info.isPending && !info.data && (
                <Alert title={t`Не вдалося завантажити адреси`}>
                    <p>{t`Без них лист не перевірити: запитайте справжні адреси у своєї організації.`}</p>
                    <Button variant="secondary" size="sm" icon={RotateCw} busy={info.isFetching} onClick={() => void info.refetch()}>
                        {t`Спробувати ще раз`}
                    </Button>
                </Alert>
            )}

            <div className={styles.compare}>
                <SampleLetter domain={domain ?? null} site={info.data?.siteUrl ?? null} />
                <section className={styles.signs}>
                    <h2>{t`Три ознаки справжнього листа`}</h2>
                    <ol>
                        <Sign
                            number={1}
                            title={t`Адреса відправника`}
                            value={expected(info.data ? (domain ? `@${domain}` : t`Уточніть у своєї організації`) : undefined)}
                        >
                            {t`Закінчується саме так, літера в літеру. Дивіться на адресу, а не на ім'я: ім'я можна вписати будь-яке.`}
                        </Sign>
                        <Sign number={2} title={t`Куди веде кнопка`} value={expected(info.data?.siteUrl)}>
                            {t`Наведіть на кнопку вказівник або затримайте на ній палець: адреса має починатися так само.`}
                        </Sign>
                        <Sign number={3} title={t`Хто надіслав`}>
                            {t`Лист про документ називає організацію. Сам файл ніколи не вкладено: його видно лише в кабінеті.`}
                        </Sign>
                    </ol>
                </section>
            </div>

            <Card variant="inverse" title={t`Чого кабінет ніколи не просить`}>
                <ul className={styles.never}>
                    <li>
                        <Icon icon={KeyRound} />
                        <strong>{t`Файл ключа чи пароль до нього`}</strong>
                        <span>{t`Ключ зчитує сторінка підписання, і він не залишає Ваш пристрій.`}</span>
                    </li>
                    <li>
                        <Icon icon={MessageSquareLock} />
                        <strong>{t`Назвати комусь код або пароль`}</strong>
                        <span>{t`Код із листа чи автентифікатора вводьте лише на сторінках кабінету.`}</span>
                    </li>
                    <li>
                        <Icon icon={CreditCard} />
                        <strong>{t`Заплатити чи щось установити`}</strong>
                        <span>{t`Ні даних картки, ні програм для роботи кабінету не потрібно.`}</span>
                    </li>
                </ul>
            </Card>

            <Card title={t`Якщо лист здається підозрілим`}>
                <ol className={styles.steps}>
                    <li>{t`Нічого в ньому не натискайте й не відповідайте на нього.`}</li>
                    <li>{t`Зателефонуйте тому, від чийого імені він надійшов, за номером, який уже знаєте, а не за вказаним у листі.`}</li>
                    <li>{t`Якщо маєте обліковий запис, відкрийте кабінет самі, набравши його адресу в браузері: справжній документ чекатиме й там.`}</li>
                </ol>
                <div className={styles.actions}>
                    <HomeLink />
                    {info.data?.externalSigning && (
                        <ButtonLink to="/sign" variant="secondary" size="sm" icon={FileSignature}>
                            {t`Ввести код запрошення`}
                        </ButtonLink>
                    )}
                </div>
            </Card>
        </PublicPage>
    );
}
