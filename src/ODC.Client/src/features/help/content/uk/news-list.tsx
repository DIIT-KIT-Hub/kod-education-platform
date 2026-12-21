import newsManageImage from "@/features/help/images/uk/news-manage.webp";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-list" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                У стрічці новин натисніть <Ui>Керування</Ui> (або <Ui>Адміністрування</Ui> → <Ui>Новини</Ui>). Тут видно новини організацій,
                новинами яких Ви керуєте (адміністратор усіх організацій бачить усі), зокрема чернетки — їх бачать лише редактори.
            </p>
            <Figure src={newsManageImage} alt="Керування новинами" caption="Керування новинами: чернетки, опубліковані й закріплені." />
            <ul>
                <li>Пошук — за заголовком або анонсом.</li>
                <li>
                    Колонки: <strong>Заголовок</strong> (натисніть його, щоб редагувати новину; під ним — категорія й організація або «Увесь
                    кабінет»), <strong>Статус</strong> («Чернетка» / «Опубліковано», «Закріплено»), <strong>Опубліковано</strong>,{" "}
                    <strong>Змінено</strong>, <strong>Автор</strong>.
                </li>
                <li>
                    <Ui>Створити новину</Ui> — написати нову.
                </li>
            </ul>
        </>
    );
}
