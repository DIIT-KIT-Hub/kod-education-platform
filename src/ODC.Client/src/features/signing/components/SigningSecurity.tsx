import { useLingui } from "@lingui/react/macro";
import { ArrowDown, ArrowRight, Building2, Landmark, Laptop, type LucideIcon } from "lucide-react";
import { watchScrollEdges } from "@/shared/lib/scrollEdges";
import layout from "@/shared/styles/layout.module.css";
import { Icon } from "@/shared/ui/Icon";
import styles from "./SigningSecurity.module.css";

/** The identifier of the caption of the table of who sees what. */
const captionId = "signing-security-table";

/**
 * Lets the keyboard reach and scroll the table while it is wider than its room (React calls the returned function when the
 * table leaves the page).
 * @param scroller The area that scrolls, or null.
 * @returns Stops following.
 */
function followTable(scroller: HTMLDivElement | null): (() => void) | undefined {
    return scroller ? watchScrollEdges(scroller, captionId) : undefined;
}

/**
 * Props of {@link Place}.
 */
interface PlaceProps {
    /** The icon of the place. */
    readonly icon: LucideIcon;
    /** Its name. */
    readonly name: string;
    /** What gets there. */
    readonly text: string;
}

/**
 * A place outside the person's browser and the only things that reach it.
 * @param props The props.
 * @returns The list item.
 */
function Place({ icon, name, text }: PlaceProps) {
    return (
        <li className={styles.place}>
            <Icon icon={ArrowRight} className={styles.across} />
            <Icon icon={ArrowDown} className={styles.down} />
            <div>
                <h4>
                    <Icon icon={icon} />
                    {name}
                </h4>
                <p>{text}</p>
            </div>
        </li>
    );
}

/**
 * How signing keeps the key safe: the way of one signature (what happens in the browser and the little that leaves it),
 * a table of who sees what, and what the cabinet checks and the person looks after.
 * @returns The section.
 */
export function SigningSecurity() {
    const { t } = useLingui();
    const steps = [
        { title: t`Ви обираєте ключ`, text: t`Браузер читає файл прямо з Вашого пристрою й нікуди його не завантажує.` },
        { title: t`Вводите пароль`, text: t`Ключ відкривається у фоновому процесі браузера, окремо від сторінки.` },
        { title: t`Підписуєте`, text: t`Підпис обчислює офіційна бібліотека ІІТ «Користувач ЦСК» на Вашому пристрої.` },
        { title: t`Кабінет забуває ключ`, text: t`Ключ вилучають із пам'яті одразу після підпису, а також коли Ви закриваєте вікно.` },
    ];
    const browser = t`Ваш браузер`;
    const cabinet = t`Сервер кабінету`;
    const provider = t`Надавач ключа`;
    const never = t`Ніколи`;
    const yes = t`Так`;
    const rows = [
        { what: t`Особистий ключ`, browser: t`Лише під час підписання`, cabinet: never, provider: never },
        { what: t`Пароль ключа`, browser: t`Лише під час підписання`, cabinet: never, provider: never },
        { what: t`Файл, який підписуєте`, browser: yes, cabinet: t`Документ маршруту або копія, яку Ви самі зберегли`, provider: never },
        { what: t`Готовий підпис`, browser: yes, cabinet: t`Разом із документом або копією`, provider: t`Лише геш для позначки часу` },
        { what: t`Номер сертифіката`, browser: yes, cabinet: yes, provider: t`Так, щоб повідомити, чи він чинний` },
    ];
    return (
        <section className={styles.security} aria-labelledby="signing-security">
            <header className={styles.intro}>
                <h2 id="signing-security" className={layout.visuallyHidden}>{t`Безпека`}</h2>
                <p>{t`Ключ і пароль ніколи не надсилаються на сервер. Ось шлях одного підпису від початку до кінця.`}</p>
            </header>

            <div className={styles.route}>
                <div className={styles.browser} data-inverse="">
                    <h3>
                        <Icon icon={Laptop} />
                        {browser}
                    </h3>
                    <ol className={styles.steps}>
                        {steps.map((step) => (
                            <li key={step.title}>
                                <h4>{step.title}</h4>
                                <p>{step.text}</p>
                            </li>
                        ))}
                    </ol>
                </div>
                <div className={styles.outside}>
                    <h3>{t`Що виходить назовні`}</h3>
                    <ul>
                        <Place
                            icon={Building2}
                            name={cabinet}
                            text={t`Отримує готовий підпис під документом. Копію власного файлу — лише якщо Ви позначили «Зберегти копію в кабінеті».`}
                        />
                        <Place
                            icon={Landmark}
                            name={provider}
                            text={t`Через кабінет отримує два запити: чи чинний сертифікат і позначка часу для підпису. Самого файлу в них немає.`}
                        />
                    </ul>
                </div>
            </div>

            <div ref={followTable} className={styles.scroll}>
                <table className={styles.table}>
                    <caption id={captionId}>{t`Хто що бачить`}</caption>
                    <thead>
                        <tr>
                            <td />
                            <th scope="col">{browser}</th>
                            <th scope="col">{cabinet}</th>
                            <th scope="col">{provider}</th>
                        </tr>
                    </thead>
                    <tbody>
                        {rows.map((row) => (
                            <tr key={row.what}>
                                <th scope="row">{row.what}</th>
                                <td>{row.browser}</td>
                                <td data-never={row.cabinet === never || undefined}>{row.cabinet}</td>
                                <td data-never={row.provider === never || undefined}>{row.provider}</td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            <div className={styles.duties}>
                <div>
                    <h3>{t`Що перевіряє кабінет`}</h3>
                    <ul>
                        <li>{t`Бібліотека підпису: перед запуском кожен її файл звіряють із перевіреною версією.`}</li>
                        <li>{t`Документ: перед підписом його контрольна сума має збігтися із зареєстрованою.`}</li>
                        <li>{t`Підпис під документом: сервер перевіряє його, сертифікат і РНОКПП підписанта, перш ніж прийняти.`}</li>
                    </ul>
                </div>
                <div>
                    <h3>{t`Що залежить від Вас`}</h3>
                    <ul>
                        <li>{t`Не надсилайте ключ поштою чи в месенджерах і нікому не кажіть пароль, навіть колегам і підтримці.`}</li>
                        <li>{t`Зберігайте ключ на власному носії, а не на спільному комп'ютері.`}</li>
                        <li>{t`Якщо ключ загублено або його міг скопіювати хтось інший, одразу зверніться до надавача, щоб заблокувати сертифікат.`}</li>
                    </ul>
                </div>
            </div>
        </section>
    );
}
