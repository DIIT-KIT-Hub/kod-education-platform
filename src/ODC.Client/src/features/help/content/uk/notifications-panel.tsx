import { Bell, CheckCheck, Trash2 } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "notifications-panel" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Дзвіночок <Icon icon={Bell} /> (у меню ліворуч на комп'ютері, у верхній панелі на телефоні й планшеті) відкриває панель з
                останніми сповіщеннями. Непрочитані виділені крапкою; клік по сповіщенню відкриває документ, новину, чат чи звернення.{" "}
                <Ui>Позначити всі прочитаними</Ui> <Icon icon={CheckCheck} /> позначає всі прочитаними; <Ui>Усі сповіщення</Ui> веде до
                повного списку.
            </p>
            <Figure name="notifications-panel" alt="Панель сповіщень" caption="Панель сповіщень відкривається дзвіночком у меню." />
            <Figure name="notifications-page" alt="Сторінка сповіщень" caption="Сторінка «Сповіщення» з усією історією." />
            <p>
                На сторінці <Ui>Сповіщення</Ui> є вкладки <Ui>Усі</Ui> і <Ui>Непрочитані</Ui>. Кнопки біля кожного сповіщення позначають
                його прочитаним або видаляють <Icon icon={Trash2} />, а <Ui>Видалити прочитані</Ui> очищує список від прочитаних (на вкладці{" "}
                <Ui>Усі</Ui> кнопка є, лише якщо прочитані справді є).
            </p>
        </>
    );
}
