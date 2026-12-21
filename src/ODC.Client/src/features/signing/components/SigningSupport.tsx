import { useLingui } from "@lingui/react/macro";
import type { ReactNode } from "react";
import type { SignFormat } from "@/shared/signing/client";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { FormatScheme } from "./FormatScheme";
import styles from "./SigningSupport.module.css";

/**
 * Props of {@link Chapter}.
 */
interface ChapterProps {
    /** The number of the chapter. */
    readonly number: number;
    /** The heading. */
    readonly title: string;
    /** What the chapter is about, in a sentence or two. */
    readonly lead: string;
    /** The explanation. */
    readonly children: ReactNode;
}

/**
 * A chapter of the guide: its number, heading and lead on the left, the explanation on the right.
 * @param props The props.
 * @returns The chapter.
 */
function Chapter({ number, title, lead, children }: ChapterProps) {
    return (
        <section className={styles.chapter}>
            <header className={styles.chapterHead}>
                <span className={styles.number} aria-hidden="true">
                    {number}
                </span>
                <h3>{title}</h3>
                <p className={styles.lead}>{lead}</p>
            </header>
            <div className={styles.chapterBody}>{children}</div>
        </section>
    );
}

/**
 * A word of the guide and what it means.
 */
interface Term {
    /** The word. */
    readonly name: string;
    /** Its meaning. */
    readonly text: string;
}

/**
 * A format of the guide.
 */
interface FormatRow {
    /** The format. */
    readonly id: SignFormat;
    /** Its name. */
    readonly name: string;
    /** The extension of the signed file. */
    readonly extension: string;
    /** What it signs and where the signature is. */
    readonly what: string;
    /** When to choose it. */
    readonly when: string;
}

/**
 * Words and their meanings, one under another.
 * @param props The terms and the look of the list.
 * @returns The description list.
 */
function Terms({ items, className }: { readonly items: readonly Term[]; readonly className?: string | undefined }) {
    return (
        <dl className={className}>
            {items.map((item) => (
                <div key={item.name}>
                    <dt>{item.name}</dt>
                    <dd>{item.text}</dd>
                </div>
            ))}
        </dl>
    );
}

/**
 * What the signing tools support, told in the order of the choice a person makes: the key, the format of the file, the
 * level of the signature, then the algorithm and the provider.
 * @returns The section.
 */
export function SigningSupport() {
    const { t } = useLingui();
    const keyParts: readonly Term[] = [
        { name: t`Особистий ключ`, text: t`Ним створюють підпис. Він є лише у Вас.` },
        {
            name: t`Сертифікат`,
            text: t`Засвідчує, кому належить ключ, хто його видав і до якої дати він чинний. Зазвичай діє 1–2 роки.`,
        },
        { name: t`Пароль`, text: t`Захищає файл ключа. Кабінет його не зберігає й відновити не може.` },
    ];
    const keyFiles: readonly Term[] = [
        { name: "Key-6.dat", text: t`Найпоширеніший вигляд ключа: так називають файл ДПС та багато інших надавачів.` },
        { name: ".pfx, .p12", text: t`Контейнер PKCS#12: ключ і сертифікати можуть лежати в одному файлі.` },
        { name: ".jks", text: t`Сховище ключів Java. У такому файлі ключі видає, зокрема, ПриватБанк.` },
        { name: ".pk8", text: t`Контейнер PKCS#8: лише ключ. Сертифікат кабінет шукає в надавача.` },
        { name: ".zs2", text: t`Формат ключів окремих надавачів, зокрема ЦСК «Україна».` },
    ];
    const formats: readonly FormatRow[] = [
        {
            id: "AsicE",
            name: "ASiC-E",
            extension: ".asice",
            what: t`Архів, у якому лежать один або кілька файлів разом із підписами.`,
            when: t`Коли підписуєте кілька файлів або не знаєте, що обрати.`,
        },
        {
            id: "PAdES",
            name: "PAdES",
            extension: ".pdf",
            what: t`Один файл PDF із підписом усередині. Документ і далі відкривається як звичайний PDF.`,
            when: t`Коли PDF читатимуть люди. Звичайна програма може не розпізнати підпис за ДСТУ, тож перевіряйте його в кабінеті.`,
        },
        {
            id: "CAdES",
            name: "CAdES",
            extension: ".p7s",
            what: t`Один файл будь-якого типу. Підпис лежить в окремому файлі або разом із документом.`,
            when: t`Коли отримувач просить файл .p7s.`,
        },
        {
            id: "XAdES",
            name: "XAdES",
            extension: ".xml",
            what: t`Один або кілька файлів. Підпис записано мовою XML, яку читають інформаційні системи.`,
            when: t`Коли підписаний файл приймає реєстр або інша система, що працює з XML.`,
        },
        {
            id: "AsicS",
            name: "ASiC-S",
            extension: ".asics",
            what: t`Архів з одним файлом і його підписом.`,
            when: t`Коли отримувач просить саме простий контейнер.`,
        },
    ];
    const packagings: readonly Term[] = [
        {
            name: t`Підпис окремо`,
            text: t`Файл підпису лежить поруч із документом. Надсилайте обидва: без незміненого документа підпис не перевірити.`,
        },
        { name: t`Підпис разом із документом`, text: t`Один файл містить і документ, і підпис, тож вони не загубляться одне без одного.` },
    ];
    const levels = [
        {
            adds: t`Підпис`,
            names: "CAdES-BES · B-B",
            text: t`Доводить, хто підписав і що файл не змінено. Надійно перевірити його можна, доки чинний сертифікат.`,
            chosen: false,
        },
        {
            adds: t`Позначка часу`,
            names: "CAdES-T · B-T",
            text: t`Надавач засвідчує, що на цей момент підпис уже існував.`,
            chosen: false,
        },
        {
            adds: t`Дані для перевірки`,
            names: "CAdES-X Long · B-LT",
            text: t`У файлі лежать сертифікати й відповіді про їхній статус, тож підпис можна перевірити й тоді, коли сертифікат уже не діє. CAdES-C зберігає лише посилання на ці дані.`,
            chosen: true,
        },
        {
            adds: t`Архівна позначка`,
            names: "B-LTA",
            text: t`Ще одна позначка часу захищає самі дані для перевірки. Для документів, які зберігають багато років.`,
            chosen: false,
        },
    ];
    const algorithms: readonly Term[] = [
        {
            name: t`ДСТУ 4145 з ДСТУ 7564`,
            text: t`Чинний український стандарт: підпис на еліптичних кривих із геш-функцією «Купина». За замовчуванням.`,
        },
        {
            name: t`ДСТУ 4145 з ГОСТ 34.311`,
            text: t`Попередня геш-функція. Обирайте, лише якщо отримувач працює зі старою системою.`,
        },
        {
            name: t`ECDSA та RSA`,
            text: t`Міжнародні алгоритми. Ключ такого типу завжди підписує своїм алгоритмом, хоч би що було обрано.`,
        },
    ];
    return (
        <section className={styles.guide} aria-labelledby="signing-support">
            <header className={styles.intro}>
                <h2 id="signing-support" className={layout.visuallyHidden}>{t`Що підтримується`}</h2>
                <p>{t`Підпис складається з чотирьох речей: ключа, формату файлу, рівня й алгоритму. Кабінет пропонує їх сам, а тут пояснено, що вони означають.`}</p>
            </header>

            <Chapter
                number={1}
                title={t`Ключ`}
                lead={t`Файл від кваліфікованого надавача, яким Ви підписуєте замість ручки. До нього належать три речі.`}
            >
                <Terms items={keyParts} className={styles.anatomy} />
                <h4>{t`Який файл у Вас`}</h4>
                <Terms items={keyFiles} className={styles.files} />
                <div className={styles.notes}>
                    <p>
                        <strong>{t`КЕП чи УЕП?`}</strong>{" "}
                        {t`За законом підпис файловим ключем — удосконалений (УЕП), що базується на кваліфікованому сертифікаті. Кваліфікований (КЕП) створюють ключем із захищеного носія. Якщо отримувач вимагає саме КЕП, уточніть, чи прийме він підпис файловим ключем.`}
                    </p>
                    <p>
                        <strong>{t`Хмарні ключі й токени`}</strong>{" "}
                        {t`Підписування хмарними ключами («Дія.Підпис»), токенами й смарт-картками буде додано пізніше.`}
                    </p>
                </div>
            </Chapter>

            <Chapter
                number={2}
                title={t`Формат`}
                lead={t`Визначає, який файл Ви отримаєте й де в ньому лежатиме підпис. Запитайте отримувача; якщо вимог немає, залиште ASiC-E.`}
            >
                <ul className={styles.formats}>
                    {formats.map((format) => (
                        <li key={format.id}>
                            <FormatScheme format={format.id} />
                            <div className={styles.formatName}>
                                <h4>{format.name}</h4>
                                <code>{format.extension}</code>
                                {format.id === "AsicE" && <Badge tone="inverse">{t`Рекомендовано`}</Badge>}
                            </div>
                            <p>{format.what}</p>
                            <p className={styles.when}>{format.when}</p>
                        </li>
                    ))}
                </ul>
                <Terms items={packagings} className={styles.pair} />
            </Chapter>

            <Chapter
                number={3}
                title={t`Рівень`}
                lead={t`Скільки доказів лежить поруч із підписом. Кожен наступний рівень містить усе з попередніх і додає ще одне.`}
            >
                <ol className={styles.ladder}>
                    {levels.map((level) => (
                        <li key={level.names}>
                            <h4>{level.adds}</h4>
                            <span className={styles.levelNames}>{level.names}</span>
                            <p>{level.text}</p>
                            {level.chosen && <Badge tone="outline">{t`За замовчуванням`}</Badge>}
                        </li>
                    ))}
                </ol>
            </Chapter>

            <Chapter
                number={4}
                title={t`Алгоритм і надавач`}
                lead={t`Алгоритм — це математика підпису, а надавач — той, хто видав Вам ключ і відповідає на запити про сертифікат.`}
            >
                <Terms items={algorithms} className={styles.files} />
                <h4>{t`Чиї ключі приймає кабінет`}</h4>
                <p className={styles.providers}>
                    {t`Усіх кваліфікованих надавачів із Довірчого списку: «Дія», ДПС, ПриватБанк, monobank, «Вчасно», DepositSign та інших. Зазвичай кабінет визначає надавача сам.`}
                </p>
            </Chapter>
        </section>
    );
}
